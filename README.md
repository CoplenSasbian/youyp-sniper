# 悠悠有品免费租狙击助手

> **项目性质：个人学习与技术研究。** 本项目是一次逆向分析的实践产物——研究客户端如何构造请求、如何实现加密信封、如何完成下单流程。代码按现状提供，不面向生产使用，不提供任何形式的商业服务。禁止用于商业用途（详见 [LICENSE-ADDITIONAL.md](LICENSE-ADDITIONAL.md)）。

Windows 桌面程序（WPF / .NET 10）。盯住悠悠有品免费租活动区，命中指定饰品与磨损后自动锁单，锁单成功弹桌面通知提醒支付。

## 目录结构

```
desktop/YouypSniper/      程序源码
  Domain/                 协议层：登录、轮询、匹配、下单、通知、任务
  Ui/                     WPF 界面（总览 / 任务 / 用户 / 商品浏览 / 设置）
  Assets/app.ico          应用图标
data/catalog.json         饰品全量目录（选择器数据源，2246 条）
tools/build-catalog.js    重新生成 catalog.json
installer/                MSI 打包（WiX）
nuget-local/              离线 NuGet 源（WPF-UI 及其依赖）
```

## 环境要求

- 构建：.NET 10 SDK
- 运行：.NET 10 **桌面**运行时

## 安装与运行

**方式一：解压即用（推荐）**

下载 Release 里的 portable.zip，解压到任意目录（例如 D:\YouypSniper），双击 uuyp-sniper.exe 即可。不需要管理员权限、不需要安装，config.json 与 data/ 已随包附带。

**方式二：setup.exe（IExpress 自解压，需要可写临时目录）**

双击 `youyp-sniper-x.y.z-setup.exe`，同样装到用户目录并创建快捷方式。

**方式三：MSI 安装包（需要 Windows Installer 与可写临时目录）**

按用户安装到 %LOCALAPPDATA%\Programs\YouypSniper，创建开始菜单与桌面快捷方式，卸载时连同运行数据一起清除。

> 已知限制：MSI 依赖 Windows Installer 服务。若安装时报“写入安装信息时出错”，请改用方式一。
>
> 若系统临时目录（%TEMP%）不可写，MSI 与 setup.exe 都会失败——它们都要往临时目录写东西。此时请用 ZIP：解压到任意可写目录，双击 uuyp-sniper.exe 直接运行，或运行其中的 install.bat 安装（该脚本只用 copy/mkdir，不碰临时目录）。

**前置条件**：.NET 10 桌面运行时。缺失时程序启动会弹标准提示并给出下载地址。
## 构建与运行

```bash
cd desktop/YouypSniper
dotnet build -c Release -o bin/Release/app
bin/Release/app/uuyp-sniper.exe
```

根目录 `run.bat` 是同一件事的快捷方式。

## 打包安装包

```bash
bash installer/fetch-wix.sh     # 首次：下载 WiX 3.11 到 installer/tools/wix
bash installer/build-msi.sh     # 产出 dist/悠悠有品狙击助手-1.0.0.msi
```

安装包按用户安装到 `%LOCALAPPDATA%\Programs\YouypSniper`，不需要管理员权限；程序的数据（任务、账号、图片缓存）就写在程序目录旁。

## 使用流程

1. **用户页**：短信验证码登录，可保存多个账号
2. **新建任务**：选账号 → 选活动（AC100002 / AC100005）→ 选饰品与磨损 → 设轮询间隔、最长运行时间
3. **任务页**：多个任务并行，按状态显示启动/停止/删除
4. 命中后自动下单，成功即弹桌面通知（也可配 Bark 推送到手机）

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
- 未在低权限/沙箱环境验证过的部分：系统托盘通知依赖 Windows 通知设置，专注助手会静音气泡

## 许可

本项目以 **GPL-3.0** 发布，并附加**禁止商业用途**与**衍生作品同样许可**的要求，详见 [LICENSE](LICENSE) 与 [LICENSE-ADDITIONAL.md](LICENSE-ADDITIONAL.md)。

> 注意：GPL-3.0 本身允许商业使用；附加限制使其不再是 OSI 标准开源许可。