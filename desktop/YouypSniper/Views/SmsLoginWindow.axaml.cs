using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using YouypSniper.Domain;

namespace YouypSniper.Views;

public partial class SmsLoginWindow : Window
{
    public SmsLoginWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
    }

    async void OnSend(object? sender, RoutedEventArgs e)
    {
        string phone = PhoneBox.Text?.Trim() ?? "";
        if (phone.Length != 11) { HintText.Text = "请输入 11 位手机号"; return; }
        SendBtn.IsEnabled = false;
        HintText.Text = "正在发送…";
        var r = await Login.SendPcSmsCodeAsync(AppCtx.Api, phone, AppCtx.Sid, AppCtx.Sid);
        HintText.Text = r.Ok ? "已发送，" + r.Secs + " 秒内有效" : "发送失败：" + r.Msg;
        await Task.Delay(800);
        SendBtn.IsEnabled = true;
    }

    async void OnLogin(object? sender, RoutedEventArgs e)
    {
        string phone = PhoneBox.Text?.Trim() ?? "";
        string code = CodeBox.Text?.Trim() ?? "";
        if (phone.Length != 11 || code.Length < 4) { HintText.Text = "请填写手机号和验证码"; return; }
        LoginBtn.IsEnabled = false;
        HintText.Text = "正在登录…";
        var token = await Login.SmsSignInAsync(AppCtx.Api, phone, code, AppCtx.Sid);
        if (string.IsNullOrEmpty(token))
        {
            HintText.Text = "登录失败，请检查验证码";
            LoginBtn.IsEnabled = true;
            return;
        }
        var acc = AccountStore.SaveToken(token);
        AppCtx.ReloadAccount();
        HintText.Text = "登录成功" + (acc != null ? "：uid " + acc.Uid : "");
        await Task.Delay(600);
        Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
