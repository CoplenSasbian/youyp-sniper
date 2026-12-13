# YouypSniper（源码）

Avalonia 11 / .NET 10 桌面程序。界面与业务逻辑说明见仓库根目录 README。

## 结构

```
Domain/      协议层（与界面无关，可单独复用）
  Paths.cs        运行目录与文件布局
  Config.cs       配置读写
  Crypto.cs       加密信封（RSA + AES-256-ECB）
  Http.cs         请求封装、设备头、CookieJar
  Login.cs        短信/扫码登录
  Activity.cs     免费租活动与资格
  Poll.cs         活动区轮询与命中判定
  Order.cs        挂单 → 快照 → 下单
  SkinCatalog.cs  饰品目录与匹配模型
  TaskRunner.cs   任务执行
  TaskStore.cs    任务持久化（含锁单订单快照）
  Accounts.cs     多账号
Views/       Avalonia 窗口（任务 / 账号 / 设置 / 新建任务 / 选皮肤 / 扫码 / 短信 / 详情）
Services/    启动上下文 AppCtx、窗口尺寸适配、深色标题栏
Compat/      ImageStore（图片缓存）、DesktopNotify（Win32 托盘气泡通知）、Qr（二维码编码）
Assets/      应用图标
```

## 构建

```powershell
dotnet build -c Release
dotnet run
```

发布（win-x64、框架依赖）：

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o ..\..\dist\portable-src
```

## 运行

```
uuyp-sniper.exe
```

运行数据（config.json、tasks/、accounts/、cache/、device/）写在 exe 同目录，所以程序要放在可写位置。