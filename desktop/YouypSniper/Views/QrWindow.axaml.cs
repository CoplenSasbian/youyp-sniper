using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using YouypSniper.Domain;
using YouypSniper.Ui;

namespace YouypSniper.Views;

public partial class QrWindow : Window
{
    readonly CancellationTokenSource _cts = new();
    Login.QrInfo? _qr;
    bool _done;

    public QrWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
        Opened += (_, __) => _ = PollLoopAsync();
        Closed += (_, __) => _cts.Cancel();
    }

    async Task PollLoopAsync()
    {
        try
        {
            _qr = await Login.GetQrCodeAsync(AppCtx.Api, AppCtx.Sid, _cts.Token);
            if (_qr == null)
            {
                Status.Text = "获取二维码失败，请重试";
                return;
            }
            var m = Qr.EncodeUtf8(_qr.Content);
            if (m == null) { Status.Text = "二维码内容过长"; return; }
            QrImg.Source = QrImageAv.ToBitmap(m);

            int stale = 0;
            while (!_cts.IsCancellationRequested && !_done)
            {
                var st = await Login.GetScanStatusAsync(AppCtx.Api, AppCtx.Sid, _qr.QrCodeId, _cts.Token);
                switch (st.Code)
                {
                    case 0 when !string.IsNullOrEmpty(st.LoginToken):
                        AccountStore.SaveToken(st.LoginToken!);
                        AppCtx.ReloadAccount();
                        _done = true;
                        Status.Text = "登录成功，uid " + AppCtx.Uid;
                        await Task.Delay(600);
                        Dispatcher.UIThread.Post(() => Close(true));
                        return;
                    case 0 when st.Status == 1:
                        Status.Text = "已扫码，请在手机上确认";
                        break;
                    case 0:
                        Status.Text = "等待扫码…";
                        break;
                    default:
                        stale++;
                        if (stale >= 2)
                        {
                            var nq = await Login.GetQrCodeAsync(AppCtx.Api, AppCtx.Sid, _cts.Token);
                            if (nq != null)
                            {
                                _qr = nq;
                                var nm = Qr.EncodeUtf8(nq.Content);
                                if (nm != null) QrImg.Source = QrImageAv.ToBitmap(nm);
                                Status.Text = "二维码已刷新，请重新扫码";
                                stale = 0;
                            }
                        }
                        break;
                }
                await Task.Delay(1500, _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Status.Text = "扫码失败：" + ex.Message;
        }
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
