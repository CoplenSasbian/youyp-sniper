# YouypSniper（源码）

WPF / .NET 10 桌面程序。界面与业务逻辑说明见仓库根目录 README。

## 结构

```
Domain/   协议层
  Paths.cs        运行目录与文件布局
  Config.cs       配置读写
  Crypto.cs       加密信封（RSA + AES-256-ECB）
  Http.cs         请求封装、设备头、CookieJar
  Login.cs        短信/扫码登录
  Activity.cs     免费租活动与资格
  Poll.cs         活动区轮询与命中判定
  Order.cs        挂单 → 快照 → 下单
  SkinCatalog.cs  饰品目录与匹配模型
  ImageStore.cs   饰品图缓存
  TaskRunner.cs   任务执行
  TaskStore.cs    任务持久化
  Accounts.cs     多账号
Ui/       WPF 界面（Fluent / WPF-UI）
Assets/   应用图标
```

## 构建

```bash
dotnet build -c Release -o bin/Release/app
```

依赖通过仓库根目录的 `nuget-local` 离线源还原。

## 运行

```
uuyp-sniper.exe
```

运行数据（config.json、tasks/、accounts/、cache/、device/）写在 exe 同目录，因此程序应放在可写位置。
