using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SnapMark.Core;

public static partial class BackgroundRemover
{
    // One cached analysis per source, independent of slider changes and undo snapshots.
    private sealed class Analysis
    {
        public byte[]? DepthMap;
        public NamedOnnxValue[]? Embeddings;
    }
    private static readonly ConditionalWeakTable<BitmapSource, Analysis> Cache = new();

    private static NamedOnnxValue Pixels(BitmapSource image, int width, int height, bool pad)
    {
        var scaled = new TransformedBitmap(image, new ScaleTransform(
            (double)width / image.PixelWidth, (double)height / image.PixelHeight));
        var px = Bgra(scaled);
        var tensor = new DenseTensor<float>(new[] { 1, 3, pad ? Side : height, pad ? Side : width });
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = 4 * (Math.Min(y, scaled.PixelHeight - 1) * scaled.PixelWidth + Math.Min(x, scaled.PixelWidth - 1));
            for (int c = 0; c < 3; c++)
                tensor[0, c, y, x] = (px[p + 2 - c] / 255f - Mean[c]) / Std[c];
        }
        return NamedOnnxValue.CreateFromTensor("pixel_values", tensor);
    }

    private static byte[] ResizeMap(float[] values, int stride, int rows, int w, int h,
        double width, double height, float offset, float scale)
    {
        var map = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            double v = Math.Clamp((y + .5) * height / h - .5, 0, rows - 1);
            int top = (int)v * stride, bottom = Math.Min(top + stride, (rows - 1) * stride);
            v -= (int)v;
            for (int x = 0; x < w; x++)
            {
                double u = Math.Clamp((x + .5) * width / w - .5, 0, stride - 1);
                int a = (int)u, b = Math.Min(a + 1, stride - 1);
                u -= a;
                double z = (values[top+a]*(1-u) + values[top+b]*u)*(1-v)
                         + (values[bottom+a]*(1-u) + values[bottom+b]*u)*v;
                map[y*w+x] = (byte)Math.Clamp((z - offset) * scale, 0, 255);
            }
        }
        return map;
    }

    public static byte[] DepthMap(BitmapSource image)
    {
        lock (Gate)
        {
            var cache = Cache.GetOrCreateValue(image);
            if (cache.DepthMap != null) return cache.DepthMap;
            int w = image.PixelWidth, h = image.PixelHeight;
            double ratio = Math.Min(518.0 / Math.Min(w,h), 784.0 / Math.Max(w,h));
            int Fit(int size) => Math.Max(1, (int)Math.Round(size * ratio / 14)) * 14;
            var input = Pixels(image, Fit(w), Fit(h), false);
            var session = GetSession(Depth);
            ScheduleRelease();
            using var output = session.Run(new[] { input });
            var tensor = output.First().AsTensor<float>();
            int width = tensor.Dimensions[2], height = tensor.Dimensions[1];
            var values = tensor.ToArray();
            var sorted = values.Order().ToArray();
            float min = sorted[sorted.Length/100], max = sorted[sorted.Length*99/100];
            return cache.DepthMap = ResizeMap(values, width, height, w, h, width, height,
                min, 255 / Math.Max(.00001f, max-min));
        }
    }

    public static byte[] SelectObject(BitmapSource image, double x, double y, int choice = 0)
    {
        int w = image.PixelWidth, h = image.PixelHeight;
        double scale = (double)Side / Math.Max(w,h);
        int width = Math.Max(1, (int)Math.Round(w * scale)), height = Math.Max(1, (int)Math.Round(h * scale));
        float px = (float)(x * width / w), py = (float)(y * height / h);
        float[] logits;
        lock (Gate)
        {
            var cache = Cache.GetOrCreateValue(image);
            if (cache.Embeddings == null)
            {
                var encoder = GetSession(Encoder);
                ScheduleRelease();
                using var results = encoder.Run(new[] { Pixels(image, width, height, true) });
                cache.Embeddings = results.Select(r => NamedOnnxValue.CreateFromTensor(r.Name,
                    new DenseTensor<float>(r.AsTensor<float>().ToArray(), r.AsTensor<float>().Dimensions))).ToArray();
            }
            var decoder = GetSession(Decoder);
            ScheduleRelease();
            var inputs = cache.Embeddings.Concat(new[] {
                NamedOnnxValue.CreateFromTensor("input_points", new DenseTensor<float>(new[]{ px, py }, new[]{1,1,1,2})),
                NamedOnnxValue.CreateFromTensor("input_labels", new DenseTensor<long>(new[]{ 1L }, new[]{1,1,1}))
            }).ToArray();
            using var output = decoder.Run(inputs);
            var scores = output.First(r => r.Name == "iou_scores").AsTensor<float>().ToArray();
            var masks = output.First(r => r.Name == "pred_masks").AsTensor<float>();
            int best = Enumerable.Range(0, scores.Length).OrderByDescending(i => scores[i]).ElementAt(choice);
            logits = masks.Skip(best*65536).Take(65536).ToArray();
        }
        var map = ResizeMap(logits, 256, 256, w, h, width / 4.0, height / 4.0, -1, 127.5f);
        return RefineMask(image, map);
    }
}
