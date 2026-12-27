# QingTodo · 桌面待办

一张留在 Windows 桌面上的清单。平时只看一行标题，点开就能接着写长笔记。按 **Win + D** 回到桌面，清单也在，无需一直置顶。

**[下载 Windows 免安装版](https://github.com/HAncycyLee/QingTodo/releases/latest/download/QingTodo-Windows.zip)**　·　[版本记录与校验文件](https://github.com/HAncycyLee/QingTodo/releases)　·　[MIT 许可](LICENSE)

<p>
  <img src="docs/images/list.png" width="342" alt="浅色清单，按重要程度分组，稍后组已折叠">
  <img src="docs/images/notes.png" width="342" alt="深色详情，正在记录读书笔记，内容已保存">
</p>

## 开始使用

1. 下载并解压 `QingTodo-Windows.zip`，把文件放在一个方便保留的目录里。
2. 双击 `QingTodo.exe`。在底部写下第一件事，按 **Enter** 保存。
3. 按住日期把清单拖到桌面一角。需要每天自动打开时，在右上角「…」里勾选「登录时自动启动」。

无需注册或联网。程序使用 Windows 的 .NET Framework 和 WPF，已在 64 位 Windows 10 上测试。发布的程序未做代码签名，校验方法见下文。

## 常用操作

| 想做什么 | 怎么操作 |
| --- | --- |
| 安排轻重缓急 | 把标题拖到「重要」「普通」「稍后」的组名上，或右键选择分组。在组内拖动标题可调整顺序。 |
| 只看眼前的事 | 点击组名折叠或展开，旁边的数字是未完成数量。重启后保留折叠状态。「…」里也可以一次收起所有组。 |
| 直接添加到某组 | 鼠标移到组名上，点「＋」。也可以输入标题后在输入框右侧选组。 |
| 记录细节 | 单击标题打开详情。笔记会自动保存，**Ctrl + S** 立即保存，**Esc** 或 **Ctrl + Enter** 返回清单。带纸页标记的任务已有笔记。 |
| 完成与恢复 | 点击左侧圆圈。展开底部「已完成」，再点一次即可恢复到原组。 |
| 撤销误删 | 删除后点「撤销」。提示消失后，退出程序前仍可在「…」里撤销最近一次删除。 |
| 调整窗口 | 拖动右下角改变大小，或在「…」中恢复自动高度、切换深色外观。图钉可让清单始终置顶。 |

清单默认允许其他窗口盖住。主动选择「隐藏到系统托盘」后，显示桌面也不会把它唤回。单击托盘的金色勾或重新打开程序即可。

## 数据与更新

- **本地存储**　待办、笔记和布局以明文保存在 `%LOCALAPPDATA%\QingTodo\todos.json`，保存时保留上一版 `todos.json.bak`。日期变化不会清空任务。当前 Windows 用户运行的多个版本共用同一份数据。
- **备份与升级**　在「…」中退出，复制整个 `%LOCALAPPDATA%\QingTodo` 目录备份，然后用新版替换原位置的程序。若要更换程序位置，请先关闭登录自启，移动后再开启。
- **卸载**　取消登录自启并退出，删除程序和自行创建的快捷方式。数据目录会保留。

## 校验下载

在下载目录打开 PowerShell，运行以下命令，将结果与同一版本发布页的 `SHA256SUMS.txt` 对照。

```powershell
Get-FileHash .\QingTodo-Windows.zip -Algorithm SHA256
```

## 从源码构建

在 64 位 Windows 上使用 Windows PowerShell 5.1，系统需要有 .NET Framework 4.x 编译器及 WPF。无需下载 NuGet 包。在项目根目录运行以下命令。

```powershell
.\Build.ps1         # 编译到 build\QingTodo.exe
.\Build.ps1 -Test   # 在交互式桌面运行存储、界面和窗口层级测试
.\Package.ps1       # 重新编译，在 dist 下生成 ZIP 和 SHA-256 校验文件
```

测试使用临时数据，生成的界面示例位于 `build`。手动启动 `build\QingTodo.Test.exe` 时，数据会写入 `build\test-profile`，与日常清单分开。

## 许可

[MIT License](LICENSE)
