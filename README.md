# Html2Base64 工具箱

本仓库包含两个独立的 WPF（.NET Framework 4.8）桌面工具：

| 模块 | 作用 | 主要产物 |
| --- | --- | --- |
| **ChmGenerator** | 把 HTML 帮助站点编译成 Windows CHM 手册，支持单个与批量生成 | `ChmGenerator\bin\Release\ChmGenerator.exe` |
| **HtmlBase64Embedder** | 把 HTML 项目中的图片、字体等本地资源嵌入为 Base64 Data URI，并用 WebView2 预览 | `HtmlBase64Embedder\bin\Release\HtmlBase64Embedder.exe` |

两个工具都在 `HtmlBase64Embedder.sln` 中，可分别编译、分别打包。

---

# 一、CHM 文档生成器（ChmGenerator）

## 1. 功能描述

- 添加多个“源 HTML 目录”任务，一栏管理多个文档项目。
- **单个生成**：选中任务后生成对应的 `.chm` 文件。
- **批量生成**：按任务列表顺序依次编译全部 CHM，并显示总体进度。
- 自动扫描源目录中的 `.html` / `.htm` 文件，生成：
  - 按目录层级组织的**目录树（TOC）**；
  - 页面内 `h1` / `h2` / `h3` 标题的子目录项；
  - 以文件名称为关键词的**索引（Index）**；
  - 默认主题优先选择 `index.html` / `index.htm`，否则使用第一个 HTML 页面。
- 编译前把源目录复制到临时工作目录，并自动为没有 `id` 的标题补充锚点，**不修改原始文件**。
- 调用 HTML Help Workshop 的 `hhc.exe` 编译，实时输出编译日志。
- 界面实时显示 `hhc.exe` 是否可用、任务数量、编译进度和结果提示。
- 输出路径自动推断：源目录同级的“目录名.chm”，也可在任务列表中查看最终路径。

### 生成规则

| 项目 | 规则 |
| --- | --- |
| 扫描范围 | 源目录及子目录下的 `.html` / `.htm` 文件 |
| 目录结构 | 按源目录中的文件夹层级生成 TOC |
| 标题锚点 | 已有 `id` / `name` 直接使用；否则自动生成 `sec-级别-序号` |
| 默认主题 | `index.html` / `index.htm` → 第一个 HTML 文件 |
| 工程文件编码 | GBK（兼容 HTML Help Workshop 中文环境） |
| 临时目录 | `%TEMP%\WpfChmBuild_<GUID>`，编译结束后自动删除 |
| 输出文件 | 任务中记录的 `OutputChmPath`，默认在源目录同级 |

## 2. 界面布局

主窗口采用“顶部横幅 + 编译环境 + 左侧任务 + 右侧执行/日志”的布局：

```text
┌──────────────────────────────────────────────────────────────┐
│  顶部横幅：应用名称、简介、hhc 状态、任务数量                  │
├──────────────────────────────────────────────────────────────┤
│  编译环境：hhc.exe 路径输入框 [浏览...]  ● 状态               │
├───────────────────────────────────┬──────────────────────────┤
│  任务列表                          │  生成控制                 │
│  [添加源目录任务] [移除选中任务]   │  [生成选中的 CHM]        │
│  ┌─────────────────────────────┐   │  [批量生成全部 CHM]      │
│  │ 文档标题 │ 源目录 │ 输出路径 │   │  进度条                  │
│  └─────────────────────────────┘   ├──────────────────────────┤
│  底部提示                          │  运行日志      [清空日志] │
└───────────────────────────────────┴──────────────────────────┘
```

各区域说明：

| 区域 | 内容与作用 |
| --- | --- |
| 顶部横幅 | 显示工具名称、用途简介；右侧圆角标签显示 `hhc.exe` 状态和任务总数 |
| 编译环境 | 输入或浏览选择 `hhc.exe`；右侧圆点实时表示编译器是否存在 |
| 任务列表 | 表格展示“文档标题 / 源 HTML 目录 / 输出 CHM 路径”；空列表时显示引导文案 |
| 任务工具栏 | “添加源目录任务”打开文件夹选择框；“移除选中任务”删除当前行 |
| 生成控制 | 生成选中任务、批量生成全部任务；下方显示进度文字和进度条 |
| 运行日志 | 深色日志面板，按时间输出编译过程、成功/失败信息，可一键清空 |

按钮和输入框均带有悬停、按下、禁用状态；窗口最小尺寸为 1020 × 700，保证在小屏幕上仍可操作。

## 3. 使用说明

1. 安装 [HTML Help Workshop](https://learn.microsoft.com/previous-versions/windows/desktop/htmlhelp/microsoft-html-help-1-4-sdk)，确认 `hhc.exe` 存在。
   - 默认路径：`C:\Program Files (x86)\HTML Help Workshop\hhc.exe`
   - 若安装在其他位置，点击“浏览...”重新选择。
2. 确认界面右上角和“编译环境”区域的状态为 **hhc.exe 已就绪**。
3. 点击“添加源目录任务”，选择包含 `.html` / `.htm` 文件的目录。
   - 文档标题默认取默认页面（`index.html` / `index.htm`，否则第一个 HTML）的第一个 **H1**；
   - 没有 H1 时回退到目录名；
   - 输出路径默认为源目录同级的 `<H1>.chm`，文件名中的非法字符会替换为下划线。
4. 在任务列表中选中一行，点击“生成选中的 CHM”生成单个文件。
5. 或直接点击“批量生成全部 CHM”，按列表顺序编译全部任务。
6. 在“运行日志”中查看过程与结果；成功后可在推断的输出路径找到 `.chm`。

目录生成规则：

- 每个 HTML 页面作为一个一级目录项，名称取该页 H1；页面首个 H1 不会再额外生成重复节点。
- 页面内 H2 为第二级，H3 及更深的 H4~H6 统一归入第三级。
- TOC 最大深度固定为 3 级，层级嵌套保持闭合，不会出现重复或越级嵌套。
- 同一页面内后续出现的 H1 按页面内章节处理，与 H2 同级。

> 建议源目录中保持完整的相对路径结构（HTML、CSS、图片等），并在编译后用 Windows 帮助查看器打开 CHM 检查目录、索引和资源是否完整。

## 4. 运行环境

- Windows 10 / Windows 11
- .NET Framework 4.8
- HTML Help Workshop（提供 `hhc.exe`）
- 编译工程需要 Visual Studio 2019 / 2022 / 2026，或带“.NET 桌面生成工具”的 Build Tools

---

# 二、HTML Base64 嵌入工具（HtmlBase64Embedder）

选择一个 HTML 项目目录，把页面实际会用到的本地图片、响应式图片和字体嵌成 Base64 Data URI，并在窗口右侧用 WebView2 直接预览转换结果。

版本：1.1.0

## 功能

- 递归处理项目中的 `.html` / `.htm`、外部 `.css`、`.js` / `.mjs`、`.json` / `.webmanifest`，以及引用了其他资源的 `.svg`。
- HTML 属性：`src`、`srcset`、`poster`、懒加载常用的 `data-src`、`data-srcset`、`data-original`、`data-lazy`，以及 `<style>` 和内联 `style`。
- `<picture>` / `<source>` / `<img>` 的 `srcset`，保留 `1x`、`2x`、`480w` 这类描述符。
- CSS：`url(...)`、`image-set(...)`、`-webkit-image-set(...)`、`@import`、`@font-face`。
- 脚本和清单：替换引号中的相对路径、站点根路径（`/assets/a.png`）以及 srcset 形式的字符串。
- 字体：`.woff`、`.woff2`、`.ttf`、`.otf`、`.eot`。光标 `.cur` 同样嵌入。
- 依赖报告：已嵌入、仍按文件引用、远程地址、未解析路径、磁盘上没有任何引用的图片和字体。
- 图标（`rel` 含 `icon`）和 `as="image"` / `as="font"` 的本地地址会嵌入。样式表、脚本、音视频继续保留文件引用。
- 带 `#fragment` 的地址不嵌入，避免拆掉 SVG sprite。
- 可选删除输出目录里已经嵌入、且没有剩余文件引用的图片和字体。源目录不会被修改。
- 转换完成后用 WebView2 打开输出中的 `index.html`，也可以在下拉框切换其他页面。

## 环境

- Windows 10 或 Windows 11
- .NET Framework 4.8
- Visual Studio 2019 / 2022 / 2026，或带“.NET 桌面生成工具”的 Build Tools
- 预览功能需要 [Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)。Windows 11 和较新的 Windows 10 通常已经安装。没有运行时时，转换仍然可以完成，只是右侧预览不可用。

## 使用

1. 运行 `HtmlBase64Embedder.exe`。
2. 选择 HTML 项目根目录。示例工程是 `SampleHtmlProject`。
3. 选择一个新的输出目录。输出不能等于源目录，也不能放在源目录里面。
4. 需要单文件化图片和字体时，再勾选删除选项。
5. 点击“开始转换”。右侧会打开入口页；日志里有依赖统计。
6. 用“刷新”或下拉框查看输出目录中的其他 HTML。

命令行（不打开窗口，适合核对结果）：

```bat
HtmlBase64Embedder.exe --convert "D:\site" "D:\site-embedded"
HtmlBase64Embedder.exe --convert "D:\site" "D:\site-embedded" --delete
```

日志写到输出目录的 `_convert-log.txt`。退出码 `0` 表示完成，`2` 表示有文件级失败，`1` 表示转换过程抛出异常。

## 示例工程覆盖的情况

`SampleHtmlProject` 用于核对四类能力：

- `index.html` 里的 `img[srcset]`、`<picture><source srcset>`、根路径 `/assets/...`、图标和内联脚本字符串
- `css/site.css` 的 `@import`、`@font-face`、`url(...)`、`image-set` 和 `-webkit-image-set`
- `js/gallery.js` 里的普通路径和 srcset 字符串
- `manifest.webmanifest` 里的图标路径
- `assets/sprite.svg` 引用另一张 SVG
- `assets/unused.svg` 只出现在普通链接里，应保留文件路径
- `assets/orphan.svg` 没有任何引用，应出现在“未被引用”日志中
- `https://example.com/logo.png` 应原样保留

`assets/demo.woff2` 只是一个很小的占位文件，用来演示字体嵌入，不是可显示的完整字体。

## 处理规则

- 相对路径按当前 HTML、CSS、JS、JSON 或 SVG 文件所在目录解析。
- 以 `/` 开头、但不是 `//` 的地址按项目根目录解析。
- `http:`、`https:`、`//`、`data:`、`blob:`、`javascript:`、`mailto:` 不改写。
- 查询串会在嵌入时去掉；`#fragment` 保留原引用，不嵌入。
- 同一个文件被多次引用时只读取一次，每个引用各写一份 Data URI。
- 删除选项只删除“至少被嵌入过一次，并且没有剩余文件路径指向它”的输出副本。普通超链接指向的图片会留下。
- `<base href>` 会改变浏览器自己的解析规则。本工具仍按文件所在目录和项目根目录解析，转换后需要看一眼预览。
- 运行时拼接出来的路径无法静态发现，例如 `"img/" + name + ".png"`。这类文件会记在未被引用或未解析里。
- 音视频不嵌入，只在日志中跟踪。很大的图片仍会嵌入，HTML 会随之变大。
- 项目目录之外的路径只记录并跳过，不会读取。

---

# 三、编译

双击或在命令行运行：

```bat
scripts\Build.bat
```

脚本会用 `vswhere` 查找 VS 2019、2022 和 18（Visual Studio 2026）里的 MSBuild，拒绝旧的 `C:\Windows\Microsoft.NET\Framework` MSBuild，然后执行 NuGet 还原和 Release 重新生成。

成功后的程序：

```text
HtmlBase64Embedder\bin\Release\HtmlBase64Embedder.exe
ChmGenerator\bin\Release\ChmGenerator.exe
```

也可以打开 `HtmlBase64Embedder.sln`，选择 `Release | Any CPU` 后生成。解决方案平台名是 `Any CPU`，工程按 Configuration 设置 `bin\Release`，避免平台名不一致时输出落到 `bin\Debug`。

---

# 四、打包

```bat
scripts\Package.bat
```

`Package.bat` 只是 ASCII 批处理入口，实际逻辑在 `scripts\Package.ps1`（UTF-8 BOM），可以避免 cmd 在解析含中文的批处理时出现乱码和命令错位。

- 双击运行结束后窗口会停留在“按任意键继续”，出错时也不会一闪而退；命令行或 CI 可传入 `--no-pause` 关闭暂停。
- 需要在 Windows 上安装 **Inno Setup 6**。脚本会自动在 `Program Files` 和注册表中查找 `ISCC.exe`，找不到时直接报错并停止。
- 如果 `publish` 中存在正在运行的已安装程序，脚本会先结束占用该目录的进程，再清理并重新打包。
- 打包过程中的暂存目录位于各模块的 `obj\packaging`，完成后会自动删除。
- 所有安装包和应用 zip 包统一输出到项目根目录的 `publish` 下。

打包流程：

1. 调用 `Build.bat` 重新编译两个工程；
2. 为每个模块建立独立的临时暂存目录（`<模块>\obj\packaging`）；
3. 复制该模块的 Release 输出、README 和运行说明，排除 `*.pdb` / `*.xml`；
4. ChmGenerator 额外复制 `htmlhelp.exe` 到暂存目录（按 `HTMLHELP_EXE` 环境变量、`ChmGenerator\htmlhelp.exe`、`scripts\htmlhelp.exe`、`C:\Users\ASUS\Downloads\htmlhelp.exe` 的顺序查找）；
5. 为每个模块生成应用 zip 包；
6. 调用 `ISCC.exe` 分别编译 `scripts\setup\ChmGenerator.iss` 和 `HtmlBase64Embedder.iss`，生成安装程序并清理暂存目录。

`publish` 目录为平铺结构，只保留安装包和应用 zip 包：

| 路径 | 内容 |
| --- | --- |
| `publish\ChmGenerator_Setup_V1.0.0.exe` | CHM 生成器安装程序 |
| `publish\ChmGenerator_V1.0.0.zip` | CHM 生成器免安装包，包含 `htmlhelp.exe` |
| `publish\HtmlBase64Embedder_Setup_V1.1.0.exe` | HTML Base64 嵌入工具安装程序 |
| `publish\HtmlBase64Embedder_V1.1.0.zip` | HTML Base64 嵌入工具免安装包 |

> 不再生成源码压缩包。

> 安装程序默认按当前用户安装到 `{autopf}\ChmGenerator` / `{autopf}\HtmlBase64Embedder`，创建开始菜单快捷方式，可选桌面快捷方式。
>
> `htmlhelp.exe` 是 HTML Help Workshop 安装程序，同时包含在 CHM 生成器的安装目录和免安装 zip 中，方便在目标机器上补齐 `hhc.exe`。仓库内已跟踪 `ChmGenerator\htmlhelp.exe`，`scripts\Package.ps1` 依次从 `HTMLHELP_EXE` 环境变量、`ChmGenerator\htmlhelp.exe`、`scripts\htmlhelp.exe`、`C:\Users\ASUS\Downloads\htmlhelp.exe` 查找该文件，因此 CI 与本地打包使用同一份文件。
>
> 版本号会自动从各工程的 `Properties\AssemblyInfo.cs` 读取，无需手工修改脚本。

---

# 五、工程结构

```text
HtmlBase64Embedder.sln
ChmGenerator\
  App.xaml
  MainWindow.xaml          CHM 生成器主界面
  MainWindow.xaml.cs
  Models\
    ChmBuildTask.cs        任务与结果模型
    ChmGeneratorService.cs 目录扫描、TOC/Index 生成、hhc 调用
    HtmlHeadingExtractor.cs 标题锚点提取
HtmlBase64Embedder\
  App.xaml
  MainWindow.xaml
  ProjectConverter.cs
  Properties\AssemblyInfo.cs
SampleHtmlProject\         两个工具都可使用的示例站点
scripts\
  Build.bat                编译
  Package.bat              打包入口
  Package.ps1              打包实现（调用 Inno Setup）
  setup\
    ChmGenerator.iss       CHM 生成器安装包脚本
    HtmlBase64Embedder.iss Base64 工具安装包脚本
  runtime-notice.txt       Base64 工具运行说明
  runtime-notice-chm.txt   CHM 生成器运行说明
README.md
```

主要依赖：

- AyuUI.Controll 1.0.2（窗口与控件主题）
- Markdig 0.36.2、Newtonsoft.Json 13.0.4、System.Text.Json 8.0.5
- HtmlAgilityPack 1.11.71、Microsoft.Web.WebView2 1.0.4370.26（仅 HtmlBase64Embedder）

---

# 六、常见问题

**找不到 hhc.exe**

安装 HTML Help Workshop，或在界面中把路径指向实际的 `hhc.exe`。状态圆点会从红色变为绿色。

**生成成功但 CHM 打开内容不全**

先检查默认主题是否存在（优先 `index.html`），以及 HTML 中引用的图片、样式是否都在源目录内。工具会把源目录中的文件以相对路径写入 `[FILES]`，请保持页面中的资源引用路径正确。

**界面或按钮显示异常**

确认 `App.xaml` 已合并 `pack://application:,,,/AyuUI.Controll;component/Themes/GenericTheme.xaml`，并且 exe 同目录存在 `AyuUI.Controll.dll`。

**打包脚本报文件占用**

关闭正在运行的 `ChmGenerator.exe` / `HtmlBase64Embedder.exe`，以及打开着 `publish` 或 `bin\Release` 中文件的程序后重试。

**打包提示找不到 ISCC.exe**

安装 Inno Setup 6（默认路径 `C:\Program Files (x86)\Inno Setup 6`），或确认注册表中的安装位置可被脚本读取。

**打包提示找不到 htmlhelp.exe**

确认 `ChmGenerator\htmlhelp.exe` 存在（仓库中已跟踪该文件）；也可以设置 `HTMLHELP_EXE` 环境变量指向其他位置，或在 `scripts\htmlhelp.exe`、`C:\Users\ASUS\Downloads\htmlhelp.exe` 放置该文件。

**编译脚本提示拒绝旧 MSBuild**

安装 Visual Studio 或 Build Tools 的“.NET 桌面生成工具”工作负载，不要使用 `C:\Windows\Microsoft.NET\Framework` 下的旧 MSBuild。
