# 构建与测试

本仓库只包含本机定制的源码、构建脚本与说明。上游传输引擎和驱动依赖按固定版本提取，来源见 [THIRD_PARTY.md](THIRD_PARTY.md)。

使用 Windows x64、Windows PowerShell 5.1、PowerShell 7、Python 3、.NET Framework 4.8、.NET SDK 8.0.428、Rust GNU x86_64-pc-windows-gnu、LLVM-MinGW UCRT x64、Inno Setup 6（含官方语言文件）和 innounp。命令在源码解压目录用 PowerShell 7 运行。设置 LLVM_BIN 到 LLVM-MinGW 的 bin 目录，确保 cargo、clang++、python、innounp 与 ISCC 在 PATH。

下载 [上游原版安装包](https://github.com/zheznanohana/nekodrop/releases/download/v3.1.2/nekodrop-3.1.2-setup.exe) 到本目录，命名 stock312.exe，只解包提取底层组件。

```powershell
if ((Get-FileHash .\stock312.exe).Hash -ne '6387ab9b4f1d5f624aa6023f2a4e09f551fd366e0656d6c5524223c50093d3d2') { throw 'hash mismatch' }
innounp.exe -x -y -q -dstock312 stock312.exe
python .\radio-src\build-ax203.py
$lib = (Resolve-Path "$env:LLVM_BIN\..\x86_64-w64-mingw32\lib").Path
$imports = (New-Item -ItemType Directory -Path imports -Force).FullName
foreach ($file in 'libnewdev.a','libwlanapi.a','libwtsapi32.a') {
    Copy-Item -LiteralPath "$lib\$file" -Destination $imports
}
$env:CARGO_TARGET_DIR = Join-Path $PWD 'cargo-build'
$env:CARGO_PROFILE_RELEASE_LTO='off'
$env:CARGO_PROFILE_RELEASE_CODEGEN_UNITS='12'
$env:RUSTFLAGS='-C link-self-contained=yes'
$env:LIBRARY_PATH=$imports
cargo rustc --manifest-path core/rust/Cargo.toml --locked -p nekodrop-service --release -- -L "native=$imports" --cfg ax203_local
cargo test --manifest-path core/rust/Cargo.toml --locked -p nekodrop-service
$p=@{ Radio='.\radio-src\build\ax203\nekodrop-radio.exe'; Service='.\cargo-build\release\nekodrop-service.exe' }
.\payload.ps1 @p -Init
.\compile.ps1 -Dotnet (Get-Command dotnet.exe).Source
.\payload.ps1 @p
ISCC.exe .\FeiTou.iss
.\check\build.ps1 -Dotnet (Get-Command dotnet.exe).Source
```

生成的安装包位于 `dist/FeiTou-1.3.1-Auto-Setup.exe`。构建步骤不会安装服务或切换无线驱动。

## 内置适配检测

编译主程序会调用 <code>check/profiles.ps1</code>，从校验过的 INF 和恢复脚本生成设备规则表，和检测窗口一同嵌入 FeiTou.exe。安装向导先核对该主程序的摘要，再以 <code>--setup-check</code> 和当前语言调用它。检测报告经标准输出传给向导，不写入日志。此模式不创建托盘，不连接投送服务。正式部署前还会用 <code>restore.ps1 -ProbeOnly</code> 独立核对设备。

运行下节自检时，<code>verify/check-ok.txt</code> 记录 10 种语言的检测结果和编码检查。检测窗口截图均由模拟数据生成。真实机器上的检测结果请仅在本机保留。

## 离线测试

1.3.1 的界面自检会在实际 WPF 控件中模拟发现和选择设备，验证同名手机、设备离开、明确选择后再发送，并对输入框、文件名称、空白区域派发模拟拖放事件。结果见 `verify/drop-ok.txt` 和 `verify/ui-ok.txt`。这些测试未涉及真实的聊天软件或浏览器拖动操作。

批量拖放自检覆盖一次拖入 12 个本地文件、两批有重叠的文件去重后保留 17 个、连续 10 次单文件拖入、一次拖入 12 个虚拟附件，以及同名文件处理、逐项移除和清空。结果见 `verify/batch-ok.txt`。回环测试结果中的 `routedFromWpfDrop` 表示测试是否使用了由界面拖放和发送操作生成的文件列表。

在同一 PowerShell 会话里执行以下命令。打包时核对 4 个上游无线程序和 42 个固件目录文件的固定摘要。Intel 无线程序仍由本地源码构建。

```powershell
.\radio-src\build\ax203\iwx_selftest.exe 'stock312\{tmp}\nekodrop-stage\radio\firmware'
.\stage\nekodrop-service-rs.exe --selftest
.\stage\nekodrop-airdrop.exe --selftest
$p = Start-Process -FilePath .\stage\FeiTou.exe -WindowStyle Hidden -ArgumentList '--selftest','verify' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw 'UI or loopback test failed' }
Get-Content .\verify\ui-ok.txt
Get-Content .\verify\loopback-result.json -Raw | ConvertFrom-Json
```

桌面测试使用通用设备名「飞投 PC」渲染界面，在本机回环地址启动两份协议引擎，传输 17 个随机模拟文件并核对内容，然后测试反向中文文字和拒收。不会连接无线服务或注册托盘。测试日志包含本地路径，只在本机保留。

1.2 的模拟测试还覆盖了空白草稿时发现设备、手机先于监听端就绪、接口重建、搜索失败后单独恢复、旧进程回调隔离、自动恢复次数限制和接收确认期间的保护。无线服务测试覆盖初始信道等待时间、固定信道、信道提示变化和上次信道缓存。桌面测试不启动驱动，无法据此判断真实 iPhone 能否完成握手。

排查时可查看本机的 `%LOCALAPPDATA%\FeiTou\session.log`。按时间先看 `radio`、`link` 和 `receiver`，再看 `looking`、`mdns query`、`tcp-connected` 和 `ask`。其中 `receiver on=True` 只说明本地开始监听，`hidden count=0` 也可能是搜索停止时清零。桌面日志只记录有限的事件、计数和状态，不写入设备名、文件名、地址或原始诊断行。

## 本地化

桌面端的十份 JSON 文件位于 i18n，编译时会嵌入 FeiTou.exe。语言偏好由当前 Windows 用户的 `HKCU\Software\FeiTou` 下的 Language 值保存。安装向导的语言列表位于 FeiTou.iss，自定义文字和启动提示位于 installer。修改语言时要同步更新 README 互链。

运行以下命令检查翻译键、格式占位符、安装提示和说明文档互链。此检查只需 Python 3，不启动安装程序或联网。

~~~powershell
python tests/check_locales.py
~~~

桌面端的 --ui-test verify 和 --selftest verify 都会通过同一语言选择控件，在待机、草稿、选中文件、连接就绪、待确认、接收中、已保存和出错状态下轮换所有语言。界面渲染结果和校验摘要位于 verify。测试使用模拟设备名，不读取或修改用户已保存的语言偏好。

## 目录

| 文件或目录 | 内容 |
| --- | --- |
| App.cs、Panel.xaml | 窗口、托盘、收发确认、进度和超时 |
| Discovery.cs | 主动搜索、接口变化、收发进程恢复、匿名诊断和模拟测试 |
| Drop.cs、VirtualFiles.cs | 拖放事件、附件流、文件暂存与清理、自检 |
| FileQueue.cs | 批量拖入、追加、列表移除、同名临时副本、从拖放到发送的回环测试 |
| Language.cs、i18n | 运行时切换、语言偏好、动态状态文案与翻译资源 |
| Transport.cs | 管道通信、AirDrop 子进程与 UTF-8 JSON 事件 |
| LoopTest.cs | 双进程回环测试 |
| core/rust | 定制服务与通信契约，已精简 Cargo 工作区并更新锁文件 |
| radio-src | Intel 无线适配及相关构建工具 |
| payload.ps1、FeiTou.iss | 组件筛选、哈希清单和安装包生成 |
| deploy.ps1、restore.ps1、remove.ps1 | 安装、应急恢复及卸载入口，涉及系统变更 |

预编译图标已经放在根目录。若需要重新生成，可在安装有 Node.js 和 `@resvg/resvg-js` 的环境中执行 `node icon.cjs`。
