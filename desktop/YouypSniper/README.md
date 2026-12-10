# 悠悠有品 · 免费租狙击助手（WPF 小程序版）

按仓库根的 SPEC.md 实现的单机小工具：UI 层用 **WPF-UI 4.3**（Fluent/Mica/暗色主题，单个纯托管包，无原生依赖），其余全部 .NET BCL 自带，仅依赖本机已装的 .NET 10 Desktop 运行时。
排版引擎与组件库来自 WPF（XAML Grid/DockPanel + MVVM），程序本体不到 1MB。

## 构建 / 运行

    cd desktop/YouypSniper
    dotnet build -c Release -o bin\Release\app
    bin\Release\app\uuyp-sniper.exe                        # GUI
    bin\Release\app\uuyp-sniper.exe --smoke    # 只读冒烟（绝不下单），报告写 D:\youyoutool\smoke_report.txt
    bin\Release\app\uuyp-sniper.exe --qrtest "文本"   # QR 自测（PNG + 矩阵 TXT）
    bin\Release\app\uuyp-sniper.exe --filterselftest  # 筛选引擎 16 条断言
    bin\Release\app\uuyp-sniper.exe --demo-picker      # 离线查看选择窗与筛选 UI

NuGet 走仓库内本地文件夹源（nuget-local/，含 WPF-UI 4.3.0 与 WPF-UI.Abstractions 4.3.0 的 nupkg；nuget.config 已 <clear/> 外部源），离线可复现，且绕开代理环境变量。

可选发布：dotnet publish -c Release

## 业务模型（v1.1 任务式）

- **活动**：仅 AC100002（免费领一单）/ AC100005（再领一单）
- **新建任务流程**：① 选用户（多账号任选）→ 查资格（自动+手动刷新，显示剩余资格/券额/是否已领取）→ 选活动资格 → ② 选饰品（**支持「整把武器 · 任意皮肤」**：只勾一个武器 chip 或关键词正好等于武器名时，列表首位插入「任意皮肤」卡片，命中该武器下任意一款皮肤即可，匹配按武器名全等，`刺刀` 不会命中 `M9刺刀`；自检 `--wishtest`）
- 选饰品（**多选 + 已选清单**：点卡片加入，底部「已选 N 款」列表逐条显示缩略图/名称/**各自的五档磨损**/移除按钮，可「清空已选」；换筛选条件不会丢选择，被过滤掉的条目仍有提示）；**性能**：关键词输入 260ms 防抖、整表一次性替换（而非逐条增删）、首屏 40 张 + 滚动到底自动续载 40 张、图片按代际丢弃过期请求；`--perf` 可输出筛选耗时→ ③ 轮询参数（间隔 / 最长运行分钟 / 干跑 / Bark）→ 添加任务；**锁到 1 单即自动结束**（一个资格对应一单，无「最大下单次数」）
- **任务按所属账号运行**：启动时用任务归属账号的 token（不是当前登录账号），token 失效则该任务失败并提示，不会串号
- **并行**：多个任务可同时运行，各自独立轮询、独立计数、独立日志
- **按钮按状态显示**：运行中 → 只显示「停止」；待运行/已停止/已失败 → 只显示「启动」；已完成 → 两个都不显示；运行中不可删除；工具栏「全部停止」仅在有任务运行时出现
- **任务列表**：显示状态（运行中/已完成/已停止/已失败）、活动、参数摘要、统计（轮询/命中/下单）、创建与结束时间；可启动/停止/看详情/删除
- **任务详情**：参数、目标饰品（带图片与磨损）、实时日志（2s 刷新，可打开日志文件）
- **用户管理**：多账号保存（accounts/<uid>.json），无"当前账号"概念；每个账号显示昵称、uid、token 到期时间与有效/过期；扫码或短信登录即新增账号，可删除；短信登录对话框默认只保留**验证码登录**（POST user/Auth/SendSignInSmsCode 发码 → POST user/Auth/SmsSignIn 登录，返回 Data.Token）；旧的「短信上行」模式已从界面移除，可用 `--login-up` 启动参数临时调回；若平台返回 ImgVerifyUrl（要求图形验证码）当前版本不做识别，改用扫码登录；短信登录为独立对话框：显示发信号码/内容（可复制）→ 填手机号 → 手动「检测一次」（无轮询，没检测到隔几秒再点）→ 成功后按钮变为「完成」再关闭窗口；新建任务时显式选择用哪个账号，任务按该账号的 token 运行
- 设置页：新建任务默认参数（间隔/最长运行/干跑，保存到 config.json 的 taskDefaults，新建时预填；未配置时内置默认 **2500ms / 30 分钟 / 干跑关**）、数据与缓存（打开数据目录、清理图片缓存、条目/任务/缓存统计）、关于；账号与登录只在「用户」页，Bark 通知只在每个任务里单独填
- 数据落盘：tasks/<id>.json + tasks/<id>.log；accounts/<uid>.json（+ .migrated 一次性迁移标记，删除账号后不会复活）
- 资格查询：**以 `weekFreeRentActivityPage` 的 `activityCertificationInfo.number` 为准**（AC100002/AC100005 各 1 次，两活动同一接口可见）；`weekFreeRentActivityDetail` 的 received/qualificationNums 是**券兑换状态**，只用于补充显示券额与是否已兑换；失败时自动退回 detail 并把原始返回写入 `qual_debug.json`；84000 = 无该活动权益

## 功能对照 SPEC


- 界面：Mica + 自绘标题栏（状态胶囊 + 窗口按钮）；左侧导航四页 —— 总览（账号/资格/监控目标大数字卡片 + 快速操作）、狙击监控（目标行卡 + 耐久 + 参数 + 运行日志）、商品浏览、设置；底部状态栏
- 商品卡样式（对齐网页版）：浅灰图区 + 耐久彩色角标（崭新绿→战痕红）+ ★ 标记 + 名称 + 红色价格行 + 稀有度；WrapPanel 自适应密排（1200 窗宽一行 4 张），右上角 + 或双击加入监控
- 监控目标来自**全量饰品目录**（data/catalog.json，2246 款 CS2 皮肤，含中文名/武器/分类/品质/图片），与"现在能不能租"完全解耦：先选"我要什么"，监控再去实时专区里碰运气
- "添加饰品"选择窗两种数据源：**全部饰品（目录，默认）** —— 分类（步枪/手枪/微型冲锋枪/重型武器/匕首/手套/装备）+ 武器（AK-47、M4A4…，服务端无关，纯本地 2246 款）+ 品质 + 关键词；**现在可租** —— 专区实时快照，供参考。底部统一指定"可接受磨损"（5 档，默认全选），确认后写入愿望清单
- 匹配规则：专区条目名称包含某款愿望皮肤名，且该皮肤的磨损集合接受条目当前磨损 —— **磨损按皮肤独立设置**：添加时可批量设默认值，之后点监控列表每行右侧铅笔单独调整（每款可不同）
- 目录数据来源：ByMykel/CSGO-API 中文数据集，精简后 767KB 本地文件；刷新用 `node tools/build-catalog.js`
- 图片加载（ImageStore）：**weserv 缩略图（140px **PNG**，JPEG 会把透明底填成黑色）→ 直连 → 系统代理 → 原图**四路兜底；启动时自动清理缓存里的非 PNG 旧条目，按"当前可见卡片"加载（12 并发），成功落盘 `cache/icons/` 二次启动秒开；失败显示带武器名的占位图、不反复重试；状态栏汇总"图片失败 N 张"
- 信封自检：`--envtest` 用内嵌私钥做一次「响应加密→解密」往返（离线），可确认解密链路和密钥可用；`--smoke` 会实测服务端信封往返
- 诊断命令：`uuyp-sniper.exe --imgtest`（抓 3 张目录图）或 `--imgtest <url>`；结果同时写入 `imgtest_report.txt`，窗口会停留等按键（自动化加 `--no-wait`）。`--filterselftest` 同样写 `filterselftest_report.txt` 并停留
- 选择窗支持带关键词启动：`--picker 蝴蝶刀`
- 配置格式：match.items = [{ name, wears[] }]（旧版 match.skins/wears 自动升级兼容）
- 筛选逻辑在 Domain/SkinFilter.cs（纯逻辑、无 UI 依赖），自带 16 条离线断言：`--filterselftest`
- 启动参数：--smoke 只读冒烟 / --qrtest "文本" QR 自测 / --filterselftest 筛选自测 / --page=N 直达第 N 页 / --demo 离线演示卡片 / --demo-picker 离线演示选择窗
- §1 配置：读 config.json（无则 config.example.json），保存写回并留 .bak
- §2 请求头/信封：Api.AppHeaders；Crypto.MakeEnvelope = RSA-PKCS1(公钥) + AES-256-ECB(hex body)，响应用内置私钥解 sk
- §3 登录：扫码（QrWindow 内置零依赖 QR 编码器，Nayuki 算法）+ 手机短信上行（含须知提示）
- §4 活动/资格：查资格按钮 → weekFreeRentActivityDetail → qualificationNums
- §5 轮询匹配：开始狙击 → 按 categoryPriority 逐类轮询第一页，skins × wears 任一命中
- §6 下单：命中 → 挂单列表 → cashier/lease/v2 快照 → PUT order/create（铁律内建：无 commodityList、带 spuId、全用快照值、最短租期）
- §7 通知：Console.Beep 连续响铃 + Bark（sound=bell&critical=1）
- §8 须知：返回 7000002 时自动调 remind/data/push 确认后重试
- §9 风控：默认 5s+50% 抖动、429 退避 15s（两次）、干跑模式默认开启

## 网络环境说明（本机实测坑）

- UseProxy=false：直连（当前系统代理为 127.0.0.1:2080，本应用不走代理、不受影响。另注：DSH 会话环境变量里残留的 HTTP_PROXY=127.0.0.1:7890 会污染 Node/npm/curl 等工具，本文档命令均已前置清变量）
- CheckCertificateRevocationList=false：国内直连时 CRL/OCSP 端点常不可达，SChannel 会因吊销检查失败而握手失败（事件日志 0x80092013 实证）
- SslProtocols=Tls12：固定协议，排除个别链路的 TLS1.3 问题
- 从低权限/沙箱环境启动时 Windows TLS 拿不到凭证（SEC_E_NO_CREDENTIALS），日志会附提示；请正常双击运行
- 错误信息始终带内层异常，便于定位

## 目录结构

- Domain/：Paths、Config、Crypto、Http(Api)、Login、Activity、Poll、Order、Notify、Smoke —— 与 Node 参考实现 src/ 一一对应，换 UI 框架可直接平移
- Ui/：Qr（零依赖 QR 编码器，byte 模式 1..10 版、先 M 后 L）、QrImage、MainViewModel、MainWindow、QrWindow、InputDialog
- 冒烟报告：D:\youyoutool\smoke_report.txt；QR 自测产物：D:\youyoutool\qr_test.png / qr_test.txt

## 已验证 / 待确认

- 编译 0 错误；JWT uid 解码（实测 Id 为字符串，已兼容数字/字符串）
- QR 编码器经第三方 jsQR 解码验证 MATCH-OK（参考矩阵 qrcode-generator 交叉比对，ECC 修复后逐位一致）
- 沙箱内 Windows TLS 不可用（低完整性令牌，SEC_E_NO_CREDENTIALS），网络链路请在自己的终端跑一次：

    desktop\YouypSniper\bin\Release\net10.0-windows\uuyp-sniper.exe --smoke

  全 PASS 即可正式使用；GUI 内"查资格 / 浏览上新 / 开始狙击"同理。

## 安装包（MSI）

```bash
bash installer/build-msi.sh      # 产出 dist/悠悠有品狙击助手-1.0.0.msi
```

- 安装位置：`%LOCALAPPDATA%\Programs\YouypSniper`（**按用户安装，不需要管理员**；数据 tasks/accounts/cache 与程序同目录，可写）
- 快捷方式：开始菜单 + 桌面各一个
- 卸载：设置 → 应用 → 悠悠有品狙击助手
- 前置：需要 .NET 10 桌面运行时；缺失时安装包会拦下并提示下载地址
- 打包工具：`scratch-qr/wix`（WiX 3.11 绿色版）；沙箱无 Windows Installer 服务，故 light 用 `-sval` 跳过 ICE 校验
