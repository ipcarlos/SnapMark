using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SnapMark.Core;

/// <summary>A downloadable segmentation model and how to feed it.</summary>
public sealed record BgModel(string Id, string Title, string FileName, string Url, string Sha256, long Size,
    bool ImageNetStd, bool Sigmoid, string Blurb)
{
    public double SizeMb => Math.Round(Size / 1024.0 / 1024.0);
}

/// <summary>
/// Local AI background segmentation run with ONNX Runtime on the CPU (BiRefNet general lite: precise on thin limbs,
/// hands and hair). Downloaded once, only after the user agrees, verified with SHA-256 and kept in %LocalAppData%;
/// after that everything is offline.
/// </summary>
public static partial class BackgroundRemover
{
    private const int Side = 1024;
    private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
    private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };

    /// <summary>The background model: BiRefNet general lite (MIT), ONNX build from the rembg project.</summary>
    public static readonly BgModel Model = new("BiRefNet", "Background magic", "birefnet-general-lite.onnx",
        "https://github.com/danielgatis/rembg/releases/download/v0.0.0/BiRefNet-general-bb_swin_v1_tiny-epoch_232.onnx",
        "5600024376f572a557870a5eb0afb1e5961636bef4e1e22132025467d0f03333", 224_005_088, true, true,
        "Keeps arms, hands and hair perfectly in place.");

    public static BgModel Current => Model;

    /// <summary>Downloaded and ready to use.</summary>
    public static bool IsReady() => IsReady(Model);

    private static InferenceSession? _session;
    private static BgModel? _sessionModel;
    private static Timer? _releaseTimer;
    private static readonly object Gate = new();

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapMark", "Models");
    public static string PathOf(BgModel m) => Path.Combine(Folder, m.FileName);
    public static bool IsReady(BgModel m) => File.Exists(PathOf(m)) && new FileInfo(PathOf(m)).Length == m.Size;

    private const string SamUrl = "https://huggingface.co/Xenova/slimsam-77-uniform/resolve/5850ab45f587c112167512ffef949107115e26a0/onnx/";
    private static readonly BgModel Encoder = new("SamImage", "Smart object selection", "slimsam-image.onnx",
        SamUrl + "vision_encoder_quantized.onnx", "cce23c7b2e5d4f330932738fb67ba518e04b0d99ccdd1cccd22a7da4e01f2971", 8882165, true, false, "");
    private static readonly BgModel Decoder = new("SamMask", "Smart object selection", "slimsam-mask.onnx",
        SamUrl + "prompt_encoder_mask_decoder_quantized.onnx", "cb90b279f549d2cab7fd6e20c38522438c65d84bdcca3d2a764cff7d857fdce2", 4903810, true, false, "");
    private static readonly BgModel Depth = new("Depth", "Natural depth of field", "depth-v2-small.onnx",
        "https://huggingface.co/onnx-community/depth-anything-v2-small/resolve/4472b7362082ad9968fee890ca0f1e5aca36b93d/onnx/model_quantized.onnx",
        "fcf51f1b230362b28690bb9d1809bf0431f29cad20534e3f589bd7285547f20d", 27258801, true, false, "");
    public static bool CanSelect => IsReady(Encoder) && IsReady(Decoder);
    public static bool CanFocus => IsReady(Depth);
    public static BgModel[] Missing() => new[] { Model, Encoder, Decoder, Depth }.Where(m => !IsReady(m)).ToArray();
    public static string Feature(BgModel m) => m == Model ? Tr.PreciseBackgroundRemoval : m == Depth ? Tr.NaturalDepthOfField : Tr.SmartObjectSelection;
    public readonly record struct DownloadProgress(long Done, long Total, bool Verifying, string Feature);
    private static readonly SemaphoreSlim SetupLock = new(1);

    public static async Task SetupAsync(IProgress<DownloadProgress> progress, CancellationToken ct)
    {
        await SetupLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Folder);
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SnapMark/1.0");
            var files = Missing();
            long total = files.Sum(m => m.Size), completed = 0;
            foreach (var m in files)
            {
                string path = PathOf(m), tmp = path + ".part";
                long done = File.Exists(tmp) ? new FileInfo(tmp).Length : 0;
                if (done >= m.Size) done = 0;
                progress.Report(new(completed, total, false, Feature(m)));
                using var req = new HttpRequestMessage(HttpMethod.Get, m.Url);
                if (done > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(done, null);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                if (resp.StatusCode != System.Net.HttpStatusCode.PartialContent) done = 0;
                else if (resp.Content.Headers.ContentRange?.From != done) throw new IOException();
                await using (var src = await resp.Content.ReadAsStreamAsync(ct))
                await using (var dst = File.Open(tmp, done == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.None))
                {
                    var buf = new byte[65536];
                    int n;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        if (done + n > m.Size) throw new IOException();
                        await dst.WriteAsync(buf.AsMemory(0, n), ct);
                        done += n;
                        progress.Report(new(completed + done, total, false, Feature(m)));
                    }
                }
                if (done != m.Size) throw new IOException();
                completed += done;
                progress.Report(new(completed, total, true, Feature(m)));
                string hash;
                await using (var fs = File.OpenRead(tmp))
                    hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
                if (!hash.Equals(m.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tmp);
                    throw new InvalidDataException(Tr.PreparationError);
                }
                File.Move(tmp, path, true);
            }
        }
        finally { SetupLock.Release(); }
    }

    /// <summary>
    /// Returns a per-pixel foreground mask (0 = background, 255 = subject) at the image's size, with its edges
    /// refined against the full-resolution image (the model only sees 1024×1024).
    /// </summary>
    public static Task<byte[]> ComputeMaskAsync(BitmapSource image) => ComputeMaskAsync(image, Current, true);

    public static Task<byte[]> ComputeMaskAsync(BitmapSource image, bool refine) => ComputeMaskAsync(image, Current, refine);

    public static Task<byte[]> ComputeMaskAsync(BitmapSource image, BgModel model, bool refine) => Task.Run(() =>
    {
        int w = image.PixelWidth, h = image.PixelHeight;

        // 1. Resize to 1024×1024 RGB and normalise like the reference implementation.
        var scaled = new TransformedBitmap(image, new ScaleTransform(Side / (double)w, Side / (double)h));
        var rgb = new FormatConvertedBitmap(scaled, PixelFormats.Bgr32, null, 0);
        int sw = rgb.PixelWidth, sh = rgb.PixelHeight;
        var px = new byte[sw * sh * 4];
        rgb.CopyPixels(px, sw * 4, 0);

        var input = new DenseTensor<float>(new[] { 1, 3, Side, Side });
        float max = 1e-6f;
        for (int i = 0; i < px.Length; i += 4) max = Math.Max(max, Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])));
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            int o = (Math.Min(y, sh - 1) * sw + Math.Min(x, sw - 1)) * 4;
            // IS-Net: mean only; BiRefNet: ImageNet mean / std.
            float s0 = model.ImageNetStd ? Std[0] : 1, s1 = model.ImageNetStd ? Std[1] : 1, s2 = model.ImageNetStd ? Std[2] : 1;
            input[0, 0, y, x] = (px[o + 2] / max - Mean[0]) / s0;
            input[0, 1, y, x] = (px[o + 1] / max - Mean[1]) / s1;
            input[0, 2, y, x] = (px[o] / max - Mean[2]) / s2;
        }

        // 2. Inference.
        float[] pred;
        lock (Gate)
        {
            var session = GetSession(model);
            string name = session.InputMetadata.Keys.First();
            using var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) });
            pred = results.First().AsEnumerable<float>().Take(Side * Side).ToArray();
            if (model.Sigmoid) for (int i = 0; i < pred.Length; i++) pred[i] = 1f / (1f + MathF.Exp(-pred[i]));
            ScheduleRelease();
        }

        // 3. Min-max normalise and resize the mask back (bilinear).
        float mn = pred.Min(), mx = pred.Max(), range = Math.Max(mx - mn, 1e-6f);
        var mask = new byte[w * h];
        double fx = (double)Side / w, fy = (double)Side / h;
        for (int y = 0; y < h; y++)
        {
            double sy = Math.Clamp((y + 0.5) * fy - 0.5, 0, Side - 1);
            int y0 = (int)sy, y1 = Math.Min(y0 + 1, Side - 1);
            double ty = sy - y0;
            for (int x = 0; x < w; x++)
            {
                double sx = Math.Clamp((x + 0.5) * fx - 0.5, 0, Side - 1);
                int x0 = (int)sx, x1 = Math.Min(x0 + 1, Side - 1);
                double tx = sx - x0;
                double v = (pred[y0 * Side + x0] * (1 - tx) + pred[y0 * Side + x1] * tx) * (1 - ty)
                         + (pred[y1 * Side + x0] * (1 - tx) + pred[y1 * Side + x1] * tx) * ty;
                mask[y * w + x] = (byte)Math.Clamp((v - mn) / range * 255, 0, 255);
            }
        }
        return refine ? RefineMask(image, mask) : mask;
    });

    // ───────────────────────────── Edge refinement ─────────────────────────────

    /// <summary>
    /// Guided filter (He et al.) with the original image as guide: the upscaled mask's soft, blocky edges snap to
    /// the real edges of the photo (hair, glasses, fingers) while flat subject / background areas stay untouched.
    /// Uses the colour guide (3×3 covariance per pixel) so edges between different colours of similar brightness
    /// are also found.
    /// </summary>
    private static byte[] RefineMask(BitmapSource image, byte[] mask)
    {
        int w = image.PixelWidth, h = image.PixelHeight, n = w * h;
        var src = Bgra(image);
        var p = new float[n];
        for (int i = 0; i < n; i++) p[i] = mask[i] / 255f;
        var q = GuidedFilter(src, p, w, h, GuidedRadius(w, h), 1e-3f);

        var result = new byte[n];
        for (int i = 0; i < n; i++)
        {
            // Keep the model's confident interior / exterior: refinement only moves the uncertain band.
            float v = q[i], orig = p[i];
            if (orig > 0.98f) v = Math.Max(v, orig); else if (orig < 0.02f) v = Math.Min(v, Math.Max(orig, v * 0.5f));
            result[i] = (byte)Math.Clamp(v * 255f + 0.5f, 0, 255);
        }
        return result;
    }

    /// <summary>Radius ≈ a few model pixels at the image's scale.</summary>
    private static int GuidedRadius(int w, int h) => Math.Max(2, (int)Math.Round(Math.Max(w, h) / (double)Side * 3));

    /// <summary>
    /// Colour guided filter (He et al.): <paramref name="p"/> (0..1) is smoothed but its edges follow the edges of
    /// <paramref name="guide"/> (BGRA). "Fast" variant: coefficients are computed on a copy downscaled to a long side
    /// ≤ ~1600 px and applied at full resolution.
    /// </summary>
    private static float[] GuidedFilter(byte[] guide, float[] p, int w, int h, int r, float eps)
    {
        int sc = Math.Max(1, (int)Math.Ceiling(Math.Max(w, h) / 1600.0));
        int lw = (w + sc - 1) / sc, lh = (h + sc - 1) / sc, ln = lw * lh;
        int lr = Math.Max(1, (int)Math.Round(r / (double)sc));

        var I = new[] { new float[ln], new float[ln], new float[ln] };
        var lp = new float[ln];
        for (int ly = 0; ly < lh; ly++)
        for (int lx = 0; lx < lw; lx++)
        {
            float sr = 0, sg = 0, sb = 0, sm = 0; int cnt = 0;
            for (int y = ly * sc; y < Math.Min(h, ly * sc + sc); y++)
            for (int x = lx * sc; x < Math.Min(w, lx * sc + sc); x++)
            {
                int i = y * w + x;
                sr += guide[i * 4 + 2]; sg += guide[i * 4 + 1]; sb += guide[i * 4]; sm += p[i]; cnt++;
            }
            int li = ly * lw + lx; float k = 1f / (255f * cnt);
            I[0][li] = sr * k; I[1][li] = sg * k; I[2][li] = sb * k; lp[li] = sm / cnt;
        }

        var tmp = new float[ln];
        float[] Mean(float[] a) { var d = new float[ln]; BoxMean(a, d, tmp, lw, lh, lr); return d; }
        float[] MeanOf(Func<int, float> f) { var a = new float[ln]; for (int i = 0; i < ln; i++) a[i] = f(i); BoxMean(a, a, tmp, lw, lh, lr); return a; }

        var mI = new[] { Mean(I[0]), Mean(I[1]), Mean(I[2]) };
        var mp = Mean(lp);
        var a0 = MeanOf(i => I[0][i] * lp[i]); var a1 = MeanOf(i => I[1][i] * lp[i]); var a2 = MeanOf(i => I[2][i] * lp[i]);
        // Colour covariance (symmetric 3×3: rr rg rb gg gb bb)
        var vRR = MeanOf(i => I[0][i] * I[0][i]); var vRG = MeanOf(i => I[0][i] * I[1][i]); var vRB = MeanOf(i => I[0][i] * I[2][i]);
        var vGG = MeanOf(i => I[1][i] * I[1][i]); var vGB = MeanOf(i => I[1][i] * I[2][i]); var vBB = MeanOf(i => I[2][i] * I[2][i]);

        // a = (Σ + εU)⁻¹ · cov(I, p),  b = mean(p) − a · mean(I)   (arrays reused to keep memory down)
        var b = mp;
        for (int i = 0; i < ln; i++)
        {
            float r_ = mI[0][i], g_ = mI[1][i], b_ = mI[2][i], pm = mp[i];
            float c0 = a0[i] - r_ * pm, c1 = a1[i] - g_ * pm, c2 = a2[i] - b_ * pm;
            float rr = vRR[i] - r_ * r_ + eps, rg = vRG[i] - r_ * g_, rb = vRB[i] - r_ * b_;
            float gg = vGG[i] - g_ * g_ + eps, gb = vGB[i] - g_ * b_, bb = vBB[i] - b_ * b_ + eps;
            float i00 = gg * bb - gb * gb, i01 = gb * rb - rg * bb, i02 = rg * gb - gg * rb;
            float i11 = rr * bb - rb * rb, i12 = rb * rg - rr * gb, i22 = rr * gg - rg * rg;
            float det = rr * i00 + rg * i01 + rb * i02;
            if (Math.Abs(det) < 1e-12f) { a0[i] = a1[i] = a2[i] = 0; b[i] = pm; continue; }
            float inv = 1f / det;
            float x0 = (i00 * c0 + i01 * c1 + i02 * c2) * inv;
            float x1 = (i01 * c0 + i11 * c1 + i12 * c2) * inv;
            float x2 = (i02 * c0 + i12 * c1 + i22 * c2) * inv;
            a0[i] = x0; a1[i] = x1; a2[i] = x2;
            b[i] = pm - x0 * r_ - x1 * g_ - x2 * b_;
        }
        BoxMean(a0, a0, tmp, lw, lh, lr); BoxMean(a1, a1, tmp, lw, lh, lr); BoxMean(a2, a2, tmp, lw, lh, lr); BoxMean(b, b, tmp, lw, lh, lr);

        var q = new float[w * h];
        for (int y = 0; y < h; y++)
        {
            double sy = Math.Clamp((y + 0.5) / sc - 0.5, 0, lh - 1);
            int y0 = (int)sy, y1 = Math.Min(y0 + 1, lh - 1); float ty = (float)(sy - y0);
            for (int x = 0; x < w; x++)
            {
                double sx = Math.Clamp((x + 0.5) / sc - 0.5, 0, lw - 1);
                int x0 = (int)sx, x1 = Math.Min(x0 + 1, lw - 1); float tx = (float)(sx - x0);
                int j00 = y0 * lw + x0, j01 = y0 * lw + x1, j10 = y1 * lw + x0, j11 = y1 * lw + x1;
                float Lerp(float[] a) => (a[j00] * (1 - tx) + a[j01] * tx) * (1 - ty) + (a[j10] * (1 - tx) + a[j11] * tx) * ty;
                int i = y * w + x;
                q[i] = Lerp(a0) * (guide[i * 4 + 2] / 255f) + Lerp(a1) * (guide[i * 4 + 1] / 255f) + Lerp(a2) * (guide[i * 4] / 255f) + Lerp(b);
            }
        }
        return q;
    }

    // ───────────────────────────── Brush refinement ─────────────────────────────

    /// <summary>
    /// Applies a "smart" brush stroke to the mask. <paramref name="stroke"/> is the brush coverage (0..255, image size).
    /// Inside the stroke, pixels whose colour looks like the subject just around the stroke (for "to background") or like
    /// the background around it (for "to subject") are left alone; the rest switch. The result is then snapped to the
    /// image edges with the guided filter, so a rough stroke over hair next to a jacket only takes the hair.
    /// </summary>
    public static byte[] RefineStroke(BitmapSource image, byte[] mask, byte[] stroke, bool toBackground, double brushRadius)
    {
        int w = image.PixelWidth, h = image.PixelHeight;
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            if (stroke[y * w + x] > 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        if (x1 < 0) return mask;

        int rg = GuidedRadius(w, h);
        int ring = Math.Max(8, (int)Math.Round(brushRadius));      // how far around the stroke we sample the "other side"
        int m = ring + rg * 2 + 2;
        int ex = Math.Max(0, x0 - m), ey = Math.Max(0, y0 - m);
        int ew = Math.Min(w, x1 + m + 1) - ex, eh = Math.Min(h, y1 + m + 1) - ey, en = ew * eh;

        var guide = new byte[en * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(ex, ey, ew, eh), guide, ew * 4, 0);

        var alpha = new float[en];  // brush coverage 0..1
        var old = new float[en];    // current mask 0..1
        var hit = new float[en];    // 1 where the brush touched
        for (int y = 0; y < eh; y++)
        for (int x = 0; x < ew; x++)
        {
            int gi = (y + ey) * w + (x + ex), li = y * ew + x;
            alpha[li] = stroke[gi] / 255f;
            old[li] = mask[gi] / 255f;
            hit[li] = stroke[gi] > 0 ? 1 : 0;
        }
        var tmp = new float[en];
        var near = new float[en];
        BoxMean(hit, near, tmp, ew, eh, ring);
        // How deep inside the stroke each pixel is (≈1 in the middle, ≈0.5 on its edge). Colour protection only
        // applies on the rim — where a rough stroke spills over the subject — never in the middle of what was painted.
        var deep = new float[en];
        BoxMean(hit, deep, tmp, ew, eh, Math.Max(2, (int)Math.Round(brushRadius * 0.5)));

        // Colour models (16×16×16 RGB histograms): what is under the stroke vs. the opposite side around it.
        const int B = 16;
        var hStroke = new float[B * B * B];
        var hOther = new float[B * B * B];
        float nStroke = 0, nOther = 0;
        int Bin(int li) => (guide[li * 4 + 2] >> 4) * B * B + (guide[li * 4 + 1] >> 4) * B + (guide[li * 4] >> 4);
        for (int li = 0; li < en; li++)
        {
            if (alpha[li] > 0) { hStroke[Bin(li)] += alpha[li]; nStroke += alpha[li]; }
            else if (near[li] > 0)
            {
                bool other = toBackground ? old[li] > 0.8f : old[li] < 0.2f;
                if (other) { hOther[Bin(li)] += 1; nOther += 1; }
            }
        }
        // Spread each histogram a little so similar colours count too.
        hStroke = SmoothHistogram(hStroke, B); hOther = SmoothHistogram(hOther, B);
        bool useModel = nOther >= 40 && nStroke > 0;

        var edited = new float[en];
        for (int li = 0; li < en; li++)
        {
            float a = alpha[li], v = old[li];
            if (a > 0)
            {
                // Probability that this pixel belongs to the side we are NOT painting (so it should stay as it is).
                float keep = 0;
                if (useModel)
                {
                    int bin = Bin(li);
                    float po = hOther[bin] / nOther + 1e-4f, ps = hStroke[bin] / nStroke + 1e-4f;
                    // How much more typical this colour is of the other side than of what was painted.
                    float k = po / (po + ps);
                    // On the rim a moderate match is enough; in the middle of the stroke it must be clear,
                    // so a stroke over an object that continues outside it still wins.
                    float rim = Math.Clamp((1f - deep[li]) * 2.5f, 0f, 1f);
                    float lo = 0.5f + 0.12f * (1 - rim);
                    float t = Math.Clamp((k - lo) / 0.18f, 0f, 1f);
                    keep = t * t * (3 - 2 * t);
                }
                float change = a * (1 - keep);
                v = toBackground ? v * (1 - change) : v + (1 - v) * change;
            }
            edited[li] = v;
        }

        // Snap to the image edges, but only around the stroke; never undo the direction of the stroke.
        var snapped = GuidedFilter(guide, edited, ew, eh, rg, 1e-3f);
        var infl = new float[en];
        BoxMean(alpha, infl, tmp, ew, eh, rg * 2);
        var result = (byte[])mask.Clone();
        for (int y = 0; y < eh; y++)
        for (int x = 0; x < ew; x++)
        {
            int li = y * ew + x, gi = (y + ey) * w + (x + ex);
            float f = Math.Min(1f, infl[li] * 2f);
            if (f <= 0 && alpha[li] <= 0) continue;
            float v = edited[li] + (Math.Clamp(snapped[li], 0, 1) - edited[li]) * f;
            v = toBackground ? Math.Min(v, old[li]) : Math.Max(v, old[li]);
            result[gi] = (byte)Math.Clamp(v * 255f + 0.5f, 0, 255);
        }
        return result;
    }

    private static float[] SmoothHistogram(float[] hgm, int B)
    {
        var o = new float[hgm.Length];
        for (int r = 0; r < B; r++)
        for (int g = 0; g < B; g++)
        for (int b = 0; b < B; b++)
        {
            float v = hgm[(r * B + g) * B + b];
            if (v == 0) continue;
            for (int dr = -1; dr <= 1; dr++)
            for (int dg = -1; dg <= 1; dg++)
            for (int db = -1; db <= 1; db++)
            {
                int rr = r + dr, gg = g + dg, bb = b + db;
                if (rr < 0 || gg < 0 || bb < 0 || rr >= B || gg >= B || bb >= B) continue;
                o[(rr * B + gg) * B + bb] += v * (dr == 0 && dg == 0 && db == 0 ? 0.5f : 0.5f / 26f);
            }
        }
        return o;
    }

    /// <summary>Box mean of radius r with clamped edges; src and dst may be the same array.</summary>
    private static void BoxMean(float[] src, float[] dst, float[] tmp, int w, int h, int r)
    {
        float div = 2 * r + 1;
        // Horizontal → tmp
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = 0;
            for (int i = -r; i <= r; i++) sum += src[row + Math.Clamp(i, 0, w - 1)];
            for (int x = 0; x < w; x++)
            {
                tmp[row + x] = sum / div;
                sum += src[row + Math.Min(x + r + 1, w - 1)] - src[row + Math.Max(x - r, 0)];
            }
        }
        // Vertical → dst, row by row with per-column running sums (cache friendly)
        var col = new float[w];
        for (int i = -r; i <= r; i++) { int row = Math.Clamp(i, 0, h - 1) * w; for (int x = 0; x < w; x++) col[x] += tmp[row + x]; }
        for (int y = 0; y < h; y++)
        {
            int row = y * w, add = Math.Min(y + r + 1, h - 1) * w, sub = Math.Max(y - r, 0) * w;
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = col[x] / div;
                col[x] += tmp[add + x] - tmp[sub + x];
            }
        }
    }

    /// <summary>One model in memory at a time.</summary>
    private static InferenceSession GetSession(BgModel model)
    {
        if (_session != null && _sessionModel == model) return _session;
        _session?.Dispose();
        _session = null;
        if (!IsReady(model)) throw new FileNotFoundException("Background model not downloaded.");
        // Official ONNX Runtime builds report usage events to Windows diagnostics unless told not to.
        OrtEnv.Instance().DisableTelemetryEvents();
        using var opts = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        _session = new InferenceSession(PathOf(model), opts);
        _sessionModel = model;
        return _session;
    }

    /// <summary>Frees the RAM the model uses (hundreds of MB) after two idle minutes, keeping the app light.</summary>
    private static void ScheduleRelease()
    {
        _releaseTimer?.Dispose();
        _releaseTimer = new Timer(_ =>
        {
            lock (Gate)
            {
                _session?.Dispose();
                _session = null;
                _sessionModel = null;
            }
            GC.Collect();
        }, null, TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
    }

    // ───────────────────────────── Compositing ─────────────────────────────

    private static byte[] Bgra(BitmapSource src)
    {
        var c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var px = new byte[c.PixelWidth * c.PixelHeight * 4];
        c.CopyPixels(px, c.PixelWidth * 4, 0);
        return px;
    }

    private static BitmapSource FromBgra(byte[] px, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Subject kept, background fully transparent.</summary>
    public static BitmapSource RemoveBackground(BitmapSource original, byte[] mask)
    {
        int w = original.PixelWidth, h = original.PixelHeight;
        var px = Bgra(original);
        for (int i = 0; i < mask.Length; i++) px[i * 4 + 3] = (byte)(px[i * 4 + 3] * mask[i] / 255);
        return FromBgra(px, w, h);
    }

    /// <summary>
    /// Portrait effect: subject sharp, background blurred. <paramref name="strength"/> (slider value) is relative to
    /// the image size — the same value looks the same on a small capture and on a 4K photo (scaled to a 1500 px long side).
    /// </summary>
    public static BitmapSource BlurBackground(BitmapSource original, byte[] mask, int strength,
        byte[]? depth = null, int amount = 100, int? focus = null, byte[]? subject = null)
    {
        int w = original.PixelWidth, h = original.PixelHeight;
        int r = Math.Max(1, (int)Math.Round(strength * Math.Max(w, h) / 1500.0));
        var s = Bgra(original);
        var acc = new float[w * h * 4];
        var tmp = new float[acc.Length];
        // Radius varies continuously between adjacent weighted blur levels.
        bool variable = depth != null && amount > 0;
        int levels = variable ? Math.Min(4, r) : 1;
        int plane = variable ? focus ?? SubjectDepth(depth!, subject ?? mask) : 0;
        var previous = variable ? (byte[])s.Clone() : s;
        var source = variable ? (byte[])s.Clone() : s;
        for (int level = 1; level <= levels; level++)
        {
            int radius = (int)Math.Round(r * level / (double)levels);
            for (int i = 0; i < mask.Length; i++)
            {
                int o = i * 4;
                float wt = (255 - mask[i]) / 255f * (source[o+3] / 255f);
                acc[o] = source[o] * wt; acc[o+1] = source[o+1] * wt;
                acc[o+2] = source[o+2] * wt; acc[o+3] = wt;
            }
            for (int pass = 0; pass < 3; pass++)
            {
                BoxH(acc, tmp, w, h, radius);
                BoxV(tmp, acc, w, h, radius);
            }
            for (int i = 0; i < mask.Length; i++)
            {
                int o = i * 4;
                float distance = variable ? Math.Clamp((Math.Abs(depth![i] - plane) - 5) / 155f, 0, 1) : 1;
                float target = levels * (1 - (1-distance) * amount / 100f);
                float t = Math.Clamp(target - level + 1, 0, 1);
                for (int c = 0; c < 3; c++)
                {
                    float bg = acc[o+3] > 1e-4f ? Math.Clamp(acc[o+c] / acc[o+3], 0, 255) : source[o+c];
                    if (target >= level - 1)
                    {
                        float mixed = previous[o+c] * (1-t) + bg * t;
                        s[o+c] = (byte)Math.Clamp((source[o+c]*mask[i] + mixed*(255-mask[i]))/255f, 0, 255);
                    }
                    if (variable) previous[o+c] = (byte)bg;
                }
            }
        }
        return FromBgra(s, w, h);
    }

    private static int SubjectDepth(byte[] depth, byte[] mask)
    {
        var histogram = new int[256];
        int count = 0;
        for (int i = 0; i < depth.Length; i++)
            if (mask[i] >= 180) { histogram[depth[i]]++; count++; }
        if (count == 0) return depth[depth.Length/2];
        int remaining = count/2;
        for (int z = 0; z < 256; z++)
            if ((remaining -= histogram[z]) < 0) return z;
        return 128;
    }

    // Distance from the contour in image pixels. Keep the original soft matte at zero offset.
    public static byte[] Edges(byte[] mask, int w, int shift, int feather, byte[]? protect = null)
    {
        if (shift == 0 && feather == 0 && protect == null) return mask;
        var result = (byte[])mask.Clone();
        if (shift != 0 || feather > 0)
        {
            var d = new float[mask.Length];
            bool erode = shift < 0;
            for (int i = 0; i < d.Length; i++)
                d[i] = (mask[i] >= 128) != erode ? 0 : 1e6f;
            for (int pass = 0; pass < 2; pass++)
            {
                int step = pass == 0 ? 1 : -1;
                for (int k = 0; k < d.Length; k++)
                {
                    int i = pass == 0 ? k : d.Length-1-k;
                    bool left = k % w > 0;
                    if (left) d[i] = Math.Min(d[i], d[i-step]+1);
                    if (k < w) continue;
                    int j = i-step*w;
                    d[i] = Math.Min(d[i], d[j]+1);
                    if (left) d[i] = Math.Min(d[i], d[j-step]+1.4142f);
                    if (k % w < w-1) d[i] = Math.Min(d[i], d[j+step]+1.4142f);
                }
            }
            for (int i = 0; i < d.Length; i++)
            {
                float t = erode ? shift+d[i] : shift-d[i]+1;
                if (erode && d[i] == 0) result[i] = 0;
                else if (shift != 0) result[i] = (byte)(255*Math.Clamp(t,0,1));
                if (!erode && feather > 0)
                {
                    float a = Math.Clamp((t + feather)/(feather+1),0,1);
                    result[i] = Math.Max(result[i], (byte)(255*a*a*(3-2*a)));
                }
            }
            if (erode && feather > 0) return Edges(result, w, 0, feather, protect);
        }
        if (protect != null)
            for (int i = 0; i < result.Length; i++) result[i] = Math.Max(result[i], protect[i]);
        return result;
    }

    // Process RGB and the mask weight together. Walk rows in both passes to avoid
    // strided reads of a full-resolution image for each depth level.
    private static void BoxH(float[] source, float[] dest, int w, int h, int r)
    {
        var s = MemoryMarshal.Cast<float, Vector4>(source);
        var d = MemoryMarshal.Cast<float, Vector4>(dest.AsSpan());
        float div = 2*r + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y*w;
            var sum = Vector4.Zero;
            for (int i = -r; i <= r; i++) sum += s[row + Math.Clamp(i, 0, w-1)];
            for (int x = 0; x < w; x++)
            {
                d[row+x] = sum/div;
                sum += s[row + Math.Min(x+r+1,w-1)] - s[row + Math.Max(x-r,0)];
            }
        }
    }

    private static void BoxV(float[] source, float[] dest, int w, int h, int r)
    {
        var s = MemoryMarshal.Cast<float, Vector4>(source);
        var d = MemoryMarshal.Cast<float, Vector4>(dest.AsSpan());
        var sum = new Vector4[w];
        float div = 2*r + 1;
        for (int i = -r; i <= r; i++)
        {
            int row = Math.Clamp(i,0,h-1)*w;
            for (int x = 0; x < w; x++) sum[x] += s[row+x];
        }
        for (int y = 0; y < h; y++)
        {
            int row = y*w, add = Math.Min(y+r+1,h-1)*w, remove = Math.Max(y-r,0)*w;
            for (int x = 0; x < w; x++)
            {
                d[row+x] = sum[x]/div;
                sum[x] += s[add+x] - s[remove+x];
            }
        }
    }

    /// <summary>Puts a brush (solid colour or gradient) behind the subject. UI thread (renders the brush).</summary>
    public static BitmapSource ReplaceBackground(BitmapSource original, byte[] mask, Brush background) =>
        Blend(original, RenderBackground(background, original.PixelWidth, original.PixelHeight), mask);

    /// <summary>Same as above with a pre-rendered background; safe on any thread.</summary>
    public static BitmapSource ReplaceBackground(BitmapSource original, byte[] mask, BitmapSource background) => Blend(original, background, mask);

    /// <summary>Renders a brush to a frozen bitmap (needs the UI thread).</summary>
    public static BitmapSource RenderBackground(Brush background, int w, int h)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(background, null, new Rect(0, 0, w, h));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static BitmapSource Blend(BitmapSource subject, BitmapSource background, byte[] mask)
    {
        int w = subject.PixelWidth, h = subject.PixelHeight;
        var s = Bgra(subject);
        var b = Bgra(background);
        for (int i = 0; i < mask.Length; i++)
        {
            int m = mask[i], o = i * 4;
            s[o] = (byte)((s[o] * m + b[o] * (255 - m)) / 255);
            s[o + 1] = (byte)((s[o + 1] * m + b[o + 1] * (255 - m)) / 255);
            s[o + 2] = (byte)((s[o + 2] * m + b[o + 2] * (255 - m)) / 255);
            s[o + 3] = 255;
        }
        return FromBgra(s, w, h);
    }
}
