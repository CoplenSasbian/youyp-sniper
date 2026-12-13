# 悠悠有品免费租狙击助手

> **项目性质：个人学习与技术研究。** 本项目是一次逆向分析的实践产物——研究客户端如何构造请求、如何实现加密信封、如何完成下单流程。代码按现状提供，不面向生产使用，不提供任何形式的商业服务。禁止用于商业用途（详见 [LICENSE-ADDITIONAL.md](LICENSE-ADDITIONAL.md)）。

Windows 桌面程序（Avalonia 11 / .NET 10）。盯住悠悠有品免费租活动区，命中指定饰品与磨损后自动锁单，锁单成功提醒支付。

## 目录结构

```
desktop/YouypSniper/      程序源码（唯一的桌面工程）
  Domain/                 协议层：登录、轮询、匹配、下单、通知、任务
  Views/                  Avalonia 界面（任务 / 账号 / 设置 / 新建任务 / 选皮肤 / 扫码 / 短信 / 详情）
  Services/               启动上下文、窗口适配、深色标题栏
  Compat/                 平台相关实现（图片缓存、桌面通知、QR 编码）
  Assets/app.ico          应用图标（窗口 + exe 共用）
data/catalog.json         饰品全量目录（选择器数据源，2246 条）
tools/build-catalog.js    重新生成 catalog.json
installer/                MSI 打包（WiX）+ 便携版 zip + 升级备份脚本
```

## 环境要求

- 构建：.NET 10 SDK
- 运行：.NET 10 **运行时**（桌面端；不再需要 WPF 组件）

## 安装与运行

**方式一：便携版（推荐）**

下载 `youyp-sniper-x.y.z.zip`，解压到任意可写目录，双击 `uuyp-sniper.exe`。无需安装、无需管理员权限，`config.json` 与 `data/` 已随包附带。

**方式二：MSI 安装包**

双击 `youyp-sniper-x.y.z.msi`，按用户安装到 `%LOCALAPPDATA%\Programs\YouypSniper`，创建开始菜单与桌面快捷方式，并在「应用和功能」中登记。

> 1.1.0 起卸载**不会**删除账号、任务、图片缓存（它们就在安装目录里）。需要彻底清理时手动删掉安装目录即可。

**前置条件**：.NET 10 运行时。缺失时程序启动会弹出系统标准提示并给出下载地址。

### 从 1.0.x（WPF 版）升级到 1.1.0

1.0.x 的 MSI 卸载时会把整个安装目录删掉，所以升级前务必先备份运行数据：

```powershell
powershell -NoProfile -File installer\backup-data.ps1      # 备份 accounts/tasks/cache/device/config.json
# 安装 youyp-sniper-1.1.0.msi（旧版会被自动卸掉，安装目录被清空）
powershell -NoProfile -File installer\backup-data.ps1 -Restore   # 装完把数据拷回去
```

## 构建与运行

```powershell
dotnet build desktop\YouypSniper -c Release
dotnet run   --project desktop\YouypSniper
```

根目录 `run.bat` 是启动已构建程序的快捷方式。

## 打包发布

```powershell
powershell -NoProfile -File installer\fetch-wix.ps1        # 首次：下载 WiX 3.11 到 installer\tools\wix
powershell -NoProfile -File installer\build-portable.ps1   # dist\youyp-sniper-x.y.z.zip
powershell -NoProfile -File installer\build-msi.ps1        # dist\youyp-sniper-x.y.z.msi
# 或者一步到位
powershell -NoProfile -File build.ps1 -Msi
```

版本号只写在 `desktop/YouypSniper/YouypSniper.csproj` 的 `<Version>` 里，两个打包脚本都从那里读。发布产物是 win-x64、框架依赖版（依赖 .NET 10 运行时，约 26MB → zip 10MB 左右）。

## 使用流程

1. **账号页**：扫码或短信验证码登录，可保存多个账号
2. **新建任务**：选账号 → 选活动（AC100002 / AC100005）→ 选饰品与磨损 → 设轮询间隔、最长运行时间
3. **任务页**：多个任务并行，卡片上有状态胶囊；按状态显示启动/停止/删除
4. **任务详情**：目标饰品图、锁单订单（商品图 / 订单号 / 时间 / 价格）、实时运行日志
5. 命中后自动下单，成功后可配 Bark 推送到手机

饰品选择器按**游戏全量目录**筛选（含图片），不是只会显示当前可租的东西——后者只能反映即时库存，选不了想蹲的款式。

## 协议要点（维护必读）

- **请求头**：App 通道用 `okhttp/4.9.3` + `AppType: 4` + `App-Version` + 设备号；PC 网关（`pc-api.youpin898.com`）用 `platform: pc` + `deviceId`
- **加密信封**（仅 `cashier/lease/v2`、`bff/order/create` 等白名单接口）：
  - 请求：随机 32 位 hex 作 AES-256-ECB 密钥加密 body（输出 hex），密钥用内置**公钥** RSA-PKCS1 包裹后放 `sk` 头
  - 响应：`sk` 头用内置**私钥** RSA-PKCS1 解出 AES 密钥，再解 hex 体
  - 注意：内置私钥是 PEM 里那条 1624 字符的 base64，抄错一个字符整条链路就解不开
- **免费租资格**：取 `weekFreeRentActivityPage` 里 `activityCertificationInfo.number`；`weekFreeRentActivityDetail` 只给券状态，不含资格
- **下单**：列表拿挂单 → `cashier/lease/v2` 取快照 → `PUT bff/order/create`；body 必须用快照值（租期、单价、押金模型、`payLeaseAmount`），带 `spuId`、不带 `commodityList`
- **验证码登录**：走 PC 网关 `userAuth/smsLogin/sendSmsCode` → 取 `loginReqTicket` → `smsLogin/doLogin`（body 需 `sessionId=设备号`、`area`、`type:1`、`tenDayFreeSignIn:0`）

## 已知限制

- 命中判定基于活动区返回的在租模板；挂单被别人抢走时会换下一条，试满 `maxTryPerTemplate`（默认 3）条仍未成功则回到轮询
- 同一任务只下一单，不重复下单
- Avalonia 版的桌面通知还没接：锁单目前只写 `notify.log`（Bark 推送正常），WPF 版的托盘气泡待补
- 未在低权限/沙箱环境验证过的部分：系统通知依赖 Windows 通知设置，专注助手会静音气泡

## 许可

本项目以 **GPL-3.0** 发布，并附加**禁止商业用途**与**衍生作品同样许可**的要求，详见 [LICENSE](LICENSE) 与 [LICENSE-ADDITIONAL.md](LICENSE-ADDITIONAL.md)。

> 注意：GPL-3.0 本身允许商业使用；附加限制使其不再是 OSI 标准开源许可。