using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using SnapMark.Core;

namespace SnapMark;

internal sealed partial class ImgurWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    private readonly WebView2 _browser = new() { Width = 1, Height = 1, Visibility = Visibility.Hidden };
    private readonly bool _es = Tr.Spanish;
    private readonly SolidColorBrush _green = new(Color.FromRgb(32, 132, 91));
    private int _copyAttempt;

    public ImgurWindow(Window owner, BitmapSource image)
    {
        InitializeComponent();
        Owner = owner;
        Title = Tr.UploadImgur;
        Dismiss.ToolTip = Tr.CloseEsc;
        Handle.ToolTip = Tr.DragToMove;
        Preview.Source = image;
        Notice.Text = _es ? "La subida es anónima. Cualquiera con el enlace podrá ver la imagen. Evita compartir datos privados."
            : "Uploads are anonymous. Anyone with the link can see the image. Avoid sharing private information.";
        ProgressLabel.Text = _es ? "Subiendo a Imgur…" : "Uploading to Imgur…";
        Host.Children.Add(_browser);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) => { _closed.Cancel(); _browser.Dispose(); };
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private async void Submit(object sender, RoutedEventArgs e)
    {
        if (!Consent.IsVisible) return;
        Consent.Visibility = Visibility.Collapsed;
        Busy.Visibility = Visibility.Visible;
        Rotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(850))
            { RepeatBehavior = RepeatBehavior.Forever });
        var token = _closed.Token;
        try
        {
            var image = (BitmapSource)Preview.Source;
            if (!image.IsFrozen) image = (BitmapSource)image.GetAsFrozen();
            var data = await Task.Run(() =>
            {
                using var png = Output.EncodePng(image);
                return png.Length > 20 * 1024 * 1024 ? null : Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
            }, token);
            token.ThrowIfCancellationRequested();
            if (data == null)
            {
                ShowError(_es ? "El PNG supera los 20 MB." : "PNG exceeds 20 MB.");
                return;
            }
            Link.Text = await UploadAsync(data, token);
            SetCopyState(false);
        }
        catch (Exception)
        {
            if (!token.IsCancellationRequested)
                ShowError(_es ? "No se pudo obtener el enlace. Comprueba WebView2 y tu conexión. Si la subida comenzó, la imagen podría estar en Imgur."
                    : "No link received. Check WebView2 and your connection. If the upload started, Imgur may have received the image.");
        }
        finally
        {
            Rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            _browser.Dispose();
            if (!token.IsCancellationRequested)
            {
                Busy.Visibility = Visibility.Collapsed;
                Result.Visibility = Visibility.Visible;
                Reveal(Result);
                if (Copy.IsVisible) Copy.Focus();
            }
        }
    }

    private void ShowError(string message)
    {
        Status.Foreground = Brushes.LightSalmon;
        Status.Text = message;
        Link.Visibility = Copy.Visibility = Visibility.Collapsed;
    }

    private static void Reveal(UIElement element)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)));
    }

    private void SetCopyState(bool copied)
    {
        Status.Text = _es ? "Imagen subida a Imgur" : "Uploaded to Imgur";
        Status.Foreground = new SolidColorBrush(Color.FromRgb(116, 223, 172));
        CopyIcon.Data = Geometry.Parse(copied ? "M0,7 L5,12 L15,1" : "M5,5 H14 V14 H5 Z M1,10 V1 H10");
        CopyLabel.Text = copied ? (_es ? "Enlace copiado" : "Link copied") : (_es ? "Copiar enlace" : "Copy link");
        if (copied) Copy.Background = _green;
        else Copy.ClearValue(BackgroundProperty);
    }

    private async void CopyLink(object sender, RoutedEventArgs e)
    {
        int attempt = ++_copyAttempt;
        bool copied = Output.CopyText(Link.Text);
        SetCopyState(copied);
        if (!copied)
        {
            Status.Text = Tr.ClipboardIsBusyTryAgain;
            Status.Foreground = Brushes.LightSalmon;
            Link.Focus();
            Link.SelectAll();
            return;
        }
        Reveal(Copy);
        await Task.Delay(2200);
        if (IsVisible && attempt == _copyAttempt) SetCopyState(false);
    }
    private async Task<string> UploadAsync(string data, CancellationToken closed)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(closed);
        timeout.CancelAfter(TimeSpan.FromSeconds(100));
        var token = timeout.Token;
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapMark", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder).WaitAsync(token);
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        await _browser.EnsureCoreWebView2Async(env, options).WaitAsync(token);
        var web = _browser.CoreWebView2;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, e) => e.Cancel = true;
        web.NavigationStarting += (_, e) =>
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.GetLeftPart(UriPartial.Authority) != "https://imgur.com")
                e.Cancel = true;
        };
        web.Navigate("https://imgur.com/upload");
        const string ready = """
            location.origin === 'https://imgur.com' && location.pathname === '/upload' &&
            !!document.querySelector('input#file-input[type=file]')
            """;
        while (await web.ExecuteScriptAsync(ready).WaitAsync(token) != "true")
            await Task.Delay(350, token);

        // Check the destination in the same script that hands over the image. Never retry a submission.
        var sent = await web.ExecuteScriptAsync($$"""
            (() => {
              if (!({{ready}}) || document.querySelector('[class*="PostContent-imageWrapper"] img')) return false;
              const input = document.querySelector('input#file-input[type=file]');
              if (input.files.length) return false;
              const transfer = new DataTransfer();
              const bytes = Uint8Array.from(atob('{{data}}'), c => c.charCodeAt(0));
              transfer.items.add(new File([bytes], 'snapmark.png', {type:'image/png'}));
              input.files = transfer.files;
              input.dispatchEvent(new Event('change', {bubbles:true}));
              return true;
            })()
            """).WaitAsync(token);
        if (sent != "true") throw new InvalidOperationException();
        while (true)
        {
            await Task.Delay(500, token);
            var result = await web.ExecuteScriptAsync("""
                document.querySelector('.UploadError') ? 'error' :
                document.querySelector('[class*="PostContent-imageWrapper"] img[src^="https://i.imgur.com/"]')?.src
                """).WaitAsync(token);
            var url = JsonSerializer.Deserialize<string>(result);
            if (url == "error") throw new InvalidOperationException();
            if (url != null && Regex.IsMatch(url, @"\Ahttps://i\.imgur\.com/[a-zA-Z0-9]+\.(png|jpg|jpeg|webp)\z")) return url;
        }
    }
}
