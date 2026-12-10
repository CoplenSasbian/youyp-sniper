using System;
using System.Linq;
using System.Windows;
using System.IO;
using System.Windows.Input;
using YouypSniper.Domain;

namespace YouypSniper.Ui;

public partial class SmsLoginWindow
{
    private readonly Api _api;
    private readonly string _sid;
    private bool _busy;
    private bool _warmed;
    private readonly System.Text.StringBuilder _debug = new();
    private string _loginReqTicket = "";

    public string? Token { get; private set; }

    private SmsLoginWindow(Api api, string sid)
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        _api = api;
        _sid = sid;
        Loaded += (_, _) =>
        {
            var testNum = Environment.GetCommandLineArgs()
                .SkipWhile(a => a != "--sms-test").Skip(1).FirstOrDefault();
            if (!string.IsNullOrEmpty(testNum))
            {
                PhoneBox.Text = testNum;
                CodeBox.Text = "000000";
                _ = Dispatcher.InvokeAsync(() => OnSendCode(this, new RoutedEventArgs()));
            }
            ApplyMode();
            StatusText.Text = UpModeEnabled
                ? "发完短信后点「检测一次」；没检测到就等几秒再点一次。"
                : "填写手机号 → 点「发送验证码」→ 收到后填验证码 → 点「登录」。";
        };
    }

    private async Task LoadConfigAsync()
    {
        StatusText.Text = "正在获取短信网关…";
        var sms = await Login.GetSmsConfigAsync(_api);
        if (sms == null)
        {
            StatusText.Text = "获取短信网关失败（网络或接口变更）。点左下角「重新获取网关」重试。";
            CheckBtn.IsEnabled = false;
            RetryBtn.Visibility = Visibility.Visible;
            return;
        }
        NumberBox.Text = sms.Number;
        ContentBox.Text = sms.Content;
        RetryBtn.Visibility = Visibility.Collapsed;
        CheckBtn.IsEnabled = true;
        StatusText.Text = "发完短信后点「检测一次」；没检测到就等几秒再点一次，成功后点「完成」结束。";
    }

    private void OnRetry(object sender, RoutedEventArgs e) => _ = LoadConfigAsync();

    static readonly bool UpModeEnabled = Environment.GetCommandLineArgs().Contains("--login-up");

    private void ApplyMode()
    {
        bool up = UpModeEnabled;
        CodePanel.Visibility = up ? Visibility.Collapsed : Visibility.Visible;
        UpPanel.Visibility = up ? Visibility.Visible : Visibility.Collapsed;
        CodeLoginBtn.Visibility = up ? Visibility.Collapsed : Visibility.Visible;
        CheckBtn.Visibility = up ? Visibility.Visible : Visibility.Collapsed;
        RetryBtn.Visibility = Visibility.Collapsed;
        if (up) _ = LoadConfigAsync();
    }

    /// <summary>发码前先做一次免登录 GET，建立服务端会话（Cookie）。</summary>
    private async Task WarmupAsync()
    {
        if (_warmed) return;
        try
        {
            var cfg = await Login.GetSmsConfigAsync(_api);
            _debug.AppendLine("{\"step\":\"warmup\",\"ok\":" + (cfg != null) + "}");
        }
        catch (Exception ex)
        {
            _debug.AppendLine("{\"step\":\"warmup\",\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}");
        }
        _warmed = true;
    }

    private void DumpDebug()
    {
        try
        {
            File.WriteAllText(Path.Combine(Paths.Root, "login_debug.json"),
                "[" + string.Join("," + Environment.NewLine, _debug.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)) + "]");
        }
        catch { }
    }

    private async void OnSendCode(object sender, RoutedEventArgs e)
    {
        string phone = PhoneBox.Text.Trim();
        if (phone.Length != 11 || !phone.All(char.IsDigit)) { StatusText.Text = "请填写 11 位手机号。"; return; }
        SendCodeBtn.IsEnabled = false;
        StatusText.Text = "正在建立会话并请求验证码…";
        try
        {
            await WarmupAsync();
            // PC 网关优先（body 带 sessionId），失败再退回 App 通道
            var r = await Login.SendPcSmsCodeAsync(_api, phone, _sid, _sid, s => _debug.AppendLine(s));   // sessionId = deviceId
            if (!string.IsNullOrEmpty(r.LoginReqTicket)) _loginReqTicket = r.LoginReqTicket;
            if (!r.Ok)
            {
                var app = await Login.SendSignInSmsCodeAsync(_api, phone, _sid);
                _debug.AppendLine("{\"step\":\"appSendCode\",\"code\":" + app.Code + ",\"msg\":\"" + app.Msg.Replace("\"", "'") + "\"}");
                if (app.Ok) r = app;
            }
            DumpDebug();
            if (r.Ok)
            {
                StatusText.Text = "验证码已下发" + (r.Secs > 0 ? "（" + r.Secs + " 秒内有效）" : "") + "，请查看手机短信。";
                if (!string.IsNullOrEmpty(r.ImgVerifyUrl))
                {
                    ImgVerifyHint.Text = "平台要求图形验证码：" + r.ImgVerifyUrl;
                    StatusText.Text += " 但需要图形验证码，当前版本暂不支持自动识别。";
                }
                else ImgVerifyHint.Text = "";

            }
            else
            {
                StatusText.Text = "发送失败 code=" + r.Code + " " + r.Msg;
                if (!string.IsNullOrEmpty(r.ImgVerifyUrl)) ImgVerifyHint.Text = "图形验证码：" + r.ImgVerifyUrl;
            }
        }
        catch (Exception ex) { StatusText.Text = "发送异常：" + ex.Message; }
        finally { SendCodeBtn.IsEnabled = true; }
    }

    private async void OnCodeLogin(object sender, RoutedEventArgs e)
    {
        string phone = PhoneBox.Text.Trim();
        string code = CodeBox.Text.Trim();
        if (phone.Length != 11) { StatusText.Text = "请填写 11 位手机号。"; return; }
        if (code.Length == 0) { StatusText.Text = "请填写收到的验证码。"; return; }
        CodeLoginBtn.IsEnabled = false;
        StatusText.Text = "正在登录…";
        try
        {
            await WarmupAsync();
            var (pcToken, pcCode, pcMsg) = await Login.PcSmsLoginAsync(_api, phone, code, _sid, _loginReqTicket, _sid, s => _debug.AppendLine(s));
            var token = pcToken;
            string failMsg = "PC code=" + pcCode + " " + pcMsg;
            if (string.IsNullOrEmpty(token))
            {
                token = await Login.SmsSignInAsync(_api, phone, code, _sid);
                if (string.IsNullOrEmpty(token)) failMsg += "；App 通道也未通过";
            }
            _debug.AppendLine("{\"step\":\"signin\",\"ok\":" + (!string.IsNullOrEmpty(token)) + "}");
            DumpDebug();
            if (!string.IsNullOrEmpty(token)) { Token = token; OnSuccess(phone); return; }
            StatusText.Text = "登录失败：" + failMsg + "（原始返回见 login_debug.json）";
        }
        catch (Exception ex) { StatusText.Text = "登录异常：" + ex.Message; }
        finally { if (Token == null) CodeLoginBtn.IsEnabled = true; }
    }

    private void OnCopy(object sender, RoutedEventArgs e) => CopyText(NumberBox.Text);

    private void OnCopyContent(object sender, RoutedEventArgs e) => CopyText(ContentBox.Text);

    private static void CopyText(string text)
    {
        try { Clipboard.SetText(text); } catch { }
    }

    /// <summary>只检测一次：成功 → 切换为「完成」按钮；失败 → 提示稍后再点。</summary>
    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string phone = PhoneBox.Text.Trim();
        if (phone.Length != 11 || !phone.All(char.IsDigit))
        {
            StatusText.Text = "请填写 11 位手机号后再检测。";
            return;
        }

        _busy = true;
        CheckBtn.IsEnabled = false;
        CheckBtn.Content = "检测中…";
        try
        {
            var token = await Login.SmsUpSignInAsync(_api, phone, _sid);
            if (!string.IsNullOrEmpty(token))
            {
                Token = token;
                OnSuccess(phone);
                return;
            }
            StatusText.Text = "这次没检测到登录态（短信可能还没到）。等几秒再点「检测一次」。";
        }
        catch (Exception ex)
        {
            StatusText.Text = "检测异常：" + ex.Message + "（可再点一次）";
        }
        finally
        {
            _busy = false;
            if (Token == null)
            {
                CheckBtn.IsEnabled = true;
                CheckBtn.Content = "检测一次";
            }
        }
    }

    private void OnSuccess(string phone)
    {
        PhoneBox.IsEnabled = false;
        CodeLoginBtn.Visibility = Visibility.Collapsed;
        CancelBtn.Visibility = Visibility.Collapsed;
        RetryBtn.Visibility = Visibility.Collapsed;
        CheckBtn.Visibility = Visibility.Collapsed;
        DoneBtn.Visibility = Visibility.Visible;
        DoneBtn.Focus();
        StatusText.Text = "登录成功：" + phone + "（token 已就绪，点「完成」关闭本窗口）";
    }

    private void OnDone(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnKeyDownDialog(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (Token != null) DialogResult = true;   // 已登录：Esc 也视为完成
        else DialogResult = false;
        e.Handled = true;
    }

    public static SmsLoginWindow Create(Api api, string sid) => new(api, sid);
}
