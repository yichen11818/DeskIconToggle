# DeskIconToggle · 桌面图标一键显隐

一个常驻托盘的 Windows 小工具：**默认把桌面图标全部隐藏**，只有你用配置好的鼠标键点击桌面，图标才出现；
点一下空白就收起，或者显示 N 秒后自动收起。

**用 Win32 原生实现，不加载 WinForms / GDI+ 控件** —— 常驻 18 MB 工作集 / 9.7 MB 私有内存，
6 个线程、215 个句柄，长时间运行不增长。

- 单文件 24 KB，无安装包、无外部依赖（只用 Windows 自带的 .NET Framework 4.x）
- 触发键可配：左键 / 中键 / 右键，可叠加 Ctrl / Alt / Shift
- 多显示器可用（主屏、副屏都能触发，坐标自动换算）
- 资源管理器重启、关机注销都做了兜底，不会出现"桌面空了不知道怎么恢复"

---

## 安装

```powershell
# 下载 DeskIconToggle.exe 后，直接双击运行即可（绿色单文件）

# 或者用安装脚本：装到 %LOCALAPPDATA%\Programs\DeskIconToggle，创建开始菜单快捷方式，并设为开机自启
powershell -ExecutionPolicy Bypass -File .\install.ps1

# 需要桌面快捷方式、不要开机自启
powershell -ExecutionPolicy Bypass -File .\install.ps1 -DesktopShortcut -NoAutoStart
```

从源码编译（不需要 Visual Studio / .NET SDK）：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## 用法

1. 运行 `DeskIconToggle.exe`，桌面图标立刻消失（默认行为）。
2. **鼠标中键**点一下桌面空白处 → 图标出现。
3. 8 秒后自动收起；或者再中键点一下空白，立即收起。

托盘区会出现一个圆点图标（灰=已隐藏，绿=已显示），悬停可看当前状态和触发键。

### 托盘菜单（右键托盘图标）

```
状态：图标已隐藏          ← 只读
─────────────────────
显示桌面图标
隐藏桌面图标
─────────────────────
触发键               ▶  左键 / 中键 ✓ / 右键
需同时按住（可多选）   ▶  Ctrl / Alt / Shift
选项                 ▶  ✓ 只对桌面上的点击生效
                        ✓ 点在图标上不触发隐藏
                        ─────────────
                        ✓ 启动时隐藏图标
                        ✓ 被恢复后自动重新隐藏
显示后自动隐藏        ▶  不自动 / 3 / 5 / 8 ✓ / 12 / 20 / 30 秒
─────────────────────
开机自动启动
─────────────────────
退出
```

左键单击托盘图标 = 显示/隐藏切换。

### 选项含义

| 选项 | 作用 |
|---|---|
| **只对桌面上的点击生效** | 勾上：只有在桌面上点才响应，在浏览器/聊天窗口里点中键不会误触。取消：任意位置都响应。 |
| **点在图标上不触发隐藏** | 图标已显示时，左键点图标是去打开程序，不该顺手把图标收起来。勾上就跳过这种点击。 |
| **启动时隐藏图标** | 程序一启动就隐藏（默认开）。 |
| **被恢复后自动重新隐藏** | 资源管理器重启、按了"显示桌面图标"、系统刷新把图标放出来了，2 秒内自动再藏回去。 |
| **显示后自动隐藏** | 显示后倒计时自动收起。选"不自动"就只在你再点一次时收起。 |

---

## 配置文件 `config.ini`

和 exe 同目录，托盘菜单改动会立即写回；也可以直接编辑后重启程序。

```ini
# TriggerButton: left / middle / right
TriggerButton=middle
ModCtrl=0
ModAlt=0
ModShift=0
DesktopOnly=1
BlankOnly=1
AutoHideSec=8
StartHidden=1
KeepHidden=1
```

`1` = 开，`0` = 关。

---

## 命令行用法

可以做快捷方式或接到脚本里，执行完立即退出，不影响常驻实例：

| 命令 | 作用 | 退出码 |
|---|---|---|
| `DeskIconToggle.exe hide` | 隐藏桌面图标 | 0 |
| `DeskIconToggle.exe show` | 显示桌面图标 | 0 |
| `DeskIconToggle.exe toggle` | 切换 | 0 |
| `DeskIconToggle.exe status` | 查询状态 | 1=可见，0=已隐藏 |

---

## 实现要点

- **隐藏方式**：对桌面的 `SysListView32` 调用 `ShowWindow(SW_HIDE)`。不修改系统设置、不改注册表里"显示桌面图标"的开关，纯临时效果。
  所以退出程序时会自动把图标放回来，不会留下"桌面空着却不知道怎么恢复"的状态。
- **触发判定**：全局低级鼠标钩子（`WH_MOUSE_LL`）捕获按键 → `WindowFromPoint` 判断是否点在桌面上
  （`Progman` / `WorkerW` / `SysListView32` / `SHELLDLL_DefView` 都算）→ 命中才动作。
  点击落在浏览器、聊天软件上时不会响应。
- **图标命中**：图标已显示时，用跨进程 `LVM_HITTEST` 判断点击点是否压在某个图标上，是就放行，让资源管理器正常处理。
- **多显示器**：坐标按桌面列表窗口的位置换算，副屏在主屏左边或上面时同样准确。
- **explorer 重启**：自动重挂托盘图标、重新隐藏桌面图标、重新取窗口句柄。
- **关机 / 注销**：`WM_ENDSESSION` 时先把图标还原，避免下次开机桌面空着。
- **钩子超时保护**：`WH_MOUSE_LL` 回调里只做轻量判断，实际动作 `PostMessage` 到 UI 线程执行，
  避免回调超时被系统摘掉钩子。

---

## 注意事项

- 首次运行 Windows 可能弹 SmartScreen（程序未签名），选"更多信息 → 仍要运行"。
- 不需要管理员权限。
- 单实例运行：重复双击只会唤起已有实例。
- 想彻底停用：右键托盘 → **退出**。退出时桌面图标会恢复显示。
- 程序不联网、不写系统目录，只在 exe 同目录维护一个 `config.ini`。

---

## 目录结构

```
.
├── Program.cs                    主程序源码（纯 Win32 P/Invoke）
├── build.ps1                     一键编译
├── install.ps1                   本机安装（非管理员）
├── README.md
├── LICENSE
└── legacy/
    └── Program.winforms.cs.bak   早期 WinForms 版本（带图形设置窗口，约 32MB），仅作对照
```

## License

[MIT](LICENSE)
