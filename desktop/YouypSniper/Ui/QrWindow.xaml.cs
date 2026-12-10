using System.Windows;
using YouypSniper.Domain;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Ui;

public partial class QrWindow
{
    private readonly Api _api;
    private readonly string _deviceId;
    private readonly Action<string> _onToken;
    private CancellationTokenSource? _cts;
    private Login.QrInfo? _qr;

    private QrWindow(Api api, string deviceId, Login.QrInfo qr, Action<string> onToken)
    {
        InitializeComponent();
        _api = api;
        _deviceId = deviceId;
        _qr = qr;
        _onToken = onToken;
        RenderQr();
        Loaded += (_, _) => _ = PollLoopAsync();
        Closed += (_, _) => _cts?.Cancel();
    }

    private void RenderQr()
    {
        if (_qr == null) return;
        var m = Qr.EncodeUtf8(_qr.Content);
        if (m == null) { Status.Text = "二维码内容过长，无法编码"; return; }
        QrImg.Source = QrImage.ToImage(m, 8, 4);
    }

    private async Task PollLoopAsync()
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        int refresh = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var st = await Login.GetScanStatusAsync(_api, _deviceId, _qr!.QrCodeId, ct);
                if (st.Code == 0)
                {
                    if (st.Status == 1) Status.Text = "已扫码，请在手机上点确认…";
                    if (st.Status == 2 && st.LoginToken != null)
                    {
                        Status.Text = "登录成功，token 已保存";
                        _onToken(st.LoginToken);
                        Close();
                        return;
                    }
                }
                else if (st.Code == 1110202 || st.Code == 1110203)
                {
                    refresh++;
                    if (refresh > 3) { Status.Text = "二维码多次过期，请重新发起扫码登录"; return; }
                    Status.Text = "二维码已过期，正在刷新…";
                    var nq = await Login.GetQrCodeAsync(_api, _deviceId, ct);
                    if (nq != null) { _qr = nq; RenderQr(); continue; }
                    Status.Text = "刷新二维码失败，请重新发起";
                    return;
                }
                await Task.Delay(2000, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Status.Text = "轮询异常: " + ex.Message; }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }

    public static async Task ShowAsync(Api api, Action<string> onToken)
    {
        string deviceId = Crypto.RandHex(32);
        var qr = await Login.GetQrCodeAsync(api, deviceId);
        if (qr == null) { api.Log?.Invoke("[登录] 取二维码失败，稍后再试"); return; }
        var win = new QrWindow(api, deviceId, qr, onToken)
        {
            Owner = Application.Current.MainWindow,
        };
        win.Show();
    }
}
