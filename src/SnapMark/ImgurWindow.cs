using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using SnapMark.Core;

namespace SnapMark;

internal sealed class ImgurWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    private readonly WebView2 _browser = new() { Width = 1, Height = 1, Visibility = Visibility.Hidden };
    private readonly bool _es = Tr.Spanish;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,14,0,12) };
    private readonly Button _action = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBox _link = new() { IsReadOnly = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0,0,0,12) };

    public ImgurWindow(Window owner, BitmapSource image)
    {
        Owner = owner;
        Title = Tr.UploadImgur;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(25,32,46));
        Foreground = Brushes.White;
        FontSize = 14;
        _status.Text = _es ? "Se enviará esta imagen a Imgur sin cuenta. Cualquiera con el enlace podrá verla. Evita datos privados."
            : "This image will be sent to Imgur anonymously. Anyone with the link can see it. Avoid private information.";
        _action.Style = (Style)FindResource("PrimaryButton");
        _action.Content = Tr.UploadImgur;
        _action.Click += async (_, _) =>
        {
            if (_link.Text.Length > 0)
            {
                _status.Text = Output.CopyText(_link.Text) ? (_es ? "Enlace copiado" : "Link copied") : Tr.ClipboardIsBusyTryAgain;
                return;
            }
            _action.IsEnabled = false;
            _status.Text = _es ? "Subiendo a Imgur…" : "Uploading to Imgur…";
            try
            {
                using var png = Output.EncodePng(image);
                if (png.Length > 20 * 1024 * 1024)
                {
                    _status.Text = _es ? "El PNG supera los 20 MB." : "PNG exceeds 20 MB.";
                    return;
                }
                _link.Text = await UploadAsync(Convert.ToBase64String(png.ToArray()), _closed.Token);
                _link.Visibility = Visibility.Visible;
                _status.Text = _es ? "Imagen subida a Imgur" : "Uploaded to Imgur";
                _action.Content = _es ? "Copiar enlace" : "Copy link";
                _action.IsEnabled = true;
            }
            catch (Exception)
            {
                if (!_closed.IsCancellationRequested)
                    _status.Text = _es ? "No se pudo obtener el enlace. Comprueba WebView2 y tu conexión. Si la subida comenzó, la imagen podría estar en Imgur."
                        : "No link received. Check WebView2 and your connection. If the upload started, Imgur may have received the image.";
            }
            finally { _browser.Dispose(); }
        };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { new Image { Source = image, Height = 200, Stretch = Stretch.Uniform }, _status, _link, _action, _browser }
        };
        Closed += (_, _) => { _closed.Cancel(); _browser.Dispose(); };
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
