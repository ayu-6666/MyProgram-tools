# ChibiAnimeStudio — Q版动漫视频制作工坊

> **ChibiAnimeStudio** 是一个基于 **.NET 8 + WPF + AyuUI.Controll** 的 Windows 桌面工具。
> 上传一张**人物原型参考图**并写下**故事创意文本**后，软件按「AI 拆解分镜 → 生成 Q版关键帧 → 逐镜 TTS 配音与时长对齐 → 图生动态视频 → FFmpeg 合成导出带字幕的 MP4」的顺序，把文本变成 Q版动漫短视频。

---

## 一、项目背景

把一段故事做成短视频，通常要在多个工具之间来回切换：先用对话模型拆分镜，再用生图工具画每一帧，接着配音、量时长、用图生视频跑动画，最后用剪辑软件对齐音画、加字幕。每一步都换工具，角色形象还容易前后不一致，中途失败又要从头再来。

ChibiAnimeStudio 把这些环节串成一条本地流水线：

- **一个角色锚点**：人物原型图作为每个镜头的参考图，配合固定画风提示词，尽量保持角色外观一致；
- **多厂商混搭**：分镜 LLM、Q版生图、图生视频三个环节可以分别选择不同厂商和模型，按成本和质量自由组合；
- **断点续生成**：每完成一个镜头的图片、配音或视频就写入工程快照，中途停止或关闭软件后，下次启动会跳过已完成素材；
- **一条命令出成片**：内置 FFmpeg 合成流程，自动按配音真实时长对齐画面、拼接、混音并烧录中文字幕。

适用场景：Q版角色短剧、萌系产品介绍、儿童故事/绘本动画、社交平台竖屏或横屏短视频的快速样片。

---

## 二、功能与实现范围

| 功能 | 实现方式 |
| --- | --- |
| 分镜拆解 | 调用所选厂商的对话模型，把剧本拆成 3~6 个分镜（字段：`index`、`scene_prompt`、`camera_motion`、`narration`、`duration_seconds`） |
| Q版关键帧 | 以人物原型图 + 画风提示词为输入，调用所选厂商的图生图/文生图接口，每镜输出 `shot_XX.png` |
| 逐镜配音 | 优先调用兼容 OpenAI 格式的 `/audio/speech`；不可用时回退到 Windows 内置语音（System.Speech）离线合成，每镜输出 `shot_XX.wav` |
| 时长对齐 | 用 `ffprobe` 读取配音真实时长，把镜头时长设为「实际时长 + 0.25 秒」 |
| 图生视频 | 以关键帧为输入调用所选厂商的图生视频接口，每镜输出 `shot_XX.mp4` |
| 成片合成 | FFmpeg 归一化到 1280×720、24fps，按镜头时长缩放，拼接视频与配音，生成 `.srt` 并烧录字幕 |
| 断点恢复 | 快照写入 `workspace\project_state.json`，启动时自动恢复剧本、原型图和分镜列表，并标记缓存状态 |
| 单镜重绘 | 时间轴卡片右键「清除本镜缓存并设为待重绘」，删除该镜图片/配音/视频后只重生成这一镜 |
| 密钥保护 | 厂商 `BaseUrl`、`API Key`、`Secret`、模型选择与主题偏好保存在 `%AppData%\ChibiAnimeStudio\vendors.json`，密钥字段使用 Windows DPAPI（当前用户作用域）加密 |
| 主题切换 | 顶部「深色」开关切换深色创作模式 / 浅色办公模式，选择结果持久化 |

> 说明：软件只负责调度厂商接口与本地合成，不内置任何模型；分镜、生图、生视频的质量与计费由所选厂商决定。

---

## 三、运行环境与依赖

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 / Windows 11 |
| 运行时 | **.NET 8 Desktop Runtime**（安装包与 zip 都不包含，需要单独安装） |
| 视频合成 | **FFmpeg**，需要 `ffmpeg.exe` 与 `ffprobe.exe`（用于时长探测、画面缩放、拼接、混音、烧录字幕） |
| 语音合成 | 云端 TTS 可选；离线兜底使用 Windows 自带 `System.Speech`，无需额外安装 |
| 本地生图/生视频 | 可选，需要本机运行 ComfyUI（默认 `http://127.0.0.1:8188`） |
| 网络 | 调用云端厂商接口时需要可访问对应 API（本地 ComfyUI 除外） |

FFmpeg 的查找顺序（程序启动时解析一次）：

1. 环境变量 `FFMPEG_PATH`：值可以是 `ffmpeg.exe` 所在目录，也可以直接指向 `ffmpeg.exe`；
2. 程序所在目录（`ChibiAnimeStudio.exe` 同目录）；
3. 系统 `PATH`。

找不到 `ffmpeg.exe` 或 `ffprobe.exe` 时程序仍可启动和生成素材，状态栏会提示缺失；此时配音时长无法探测（沿用分镜给出的 `duration_seconds`），点击「③ 导出 MP4」会直接提示缺少 FFmpeg。

---

## 四、界面说明

主窗口默认 1440 × 880，最小 1160 × 720。从上到下分为：顶部工作流工具栏、中部「左设定 / 右预览」、底部分镜时间轴、最底部状态栏。

```text
┌──────────────────────────────────────────────────────────────────────┐
│ ① 拆解分镜  ② 生成全片素材  停止  ③ 导出 MP4   │ 深色 [开关]         │
│ 分镜 LLM [厂商▼][模型]  Q版生图 [厂商▼][模型]  图生视频 [厂商▼][模型] │
│ ▸ 展开厂商 API 密钥与接口地址配置（支持本地 DPAPI 加密持久化）        │
│    选择厂商 [▼]  BaseUrl [____]  API Key [****]  Secret [****]  [保存并加密密钥] │
├──────────────────────────┬───────────────────────────────────────────┤
│ 人物原型参考图  [上传/替换]│ 监视器预览                                │
│ ┌──────────────────────┐ │ ┌───────────────────────────────────────┐ │
│ │ 拖拽人物图片到此处     │ │ │ 暂无预览画面 / 关键帧 / 成片播放      │ │
│ └──────────────────────┘ │ └───────────────────────────────────────┘ │
│ Q版动漫画风预设 [▼]       │ [▶ 播放成片] [■ 停止]   成片路径          │
│ 故事剧本 / 创意描述        │                                           │
│ ┌──────────────────────┐ │                                           │
│ │ 多行文本              │ │                                           │
│ └──────────────────────┘ │                                           │
├──────────────────────────┴───────────────────────────────────────────┤
│ 分镜时间轴（横向卡片，右键可重置单镜）                                │
│ [镜头 #01][状态]  [缩略图]  [提示词]  [台词] [时长]  ……               │
├──────────────────────────────────────────────────────────────────────┤
│ 状态文字                                            [进度条]          │
└──────────────────────────────────────────────────────────────────────┘
```

### 4.1 顶部工作流工具栏

| 控件 | 作用 |
| --- | --- |
| 「① 拆解分镜」 | 用所选「分镜 LLM」厂商把剧本拆成分镜，结果会**覆盖**当前分镜列表，并立即写入工程快照。 |
| 「② 生成全片素材」 | 对每个分镜依次补齐关键帧、配音、视频；已有且文件存在的素材会跳过，只补缺失的部分。 |
| 「停止」 | 仅在「② 生成全片素材」运行期间可用，点击后取消当前任务；已完成的素材和快照会保留。 |
| 「③ 导出 MP4」 | 选择保存路径后用 FFmpeg 合成成片（含字幕）。缺少视频素材的镜头会直接报错。 |
| 「深色」开关 | 切换深色 / 浅色主题，选择结果写入配置文件。 |
| 「分镜 LLM」厂商与模型 | 拆解分镜使用的厂商和模型。模型下拉可编辑，直接输入模型名即可。 |
| 「Q版生图」厂商与模型 | 生成关键帧使用的厂商和模型。 |
| 「图生视频」厂商与模型 | 生成镜头视频使用的厂商和模型。 |

### 4.2 厂商密钥折叠面板

点击「展开厂商 API 密钥与接口地址配置（支持本地 DPAPI 加密持久化）」展开：

| 控件 | 作用 |
| --- | --- |
| 「选择厂商」 | 选择要编辑的厂商配置；切换后下方三个输入框同步显示该厂商已保存的内容。 |
| 「BaseUrl」 | 该厂商的接口根地址，可修改（例如换成自己的代理网关）。 |
| 「API Key」 | 主密钥。可灵使用 AccessKey，其余厂商使用普通 API Key。 |
| 「Secret」 | 仅可灵等需要 SecretKey 的厂商填写，其余厂商可留空。 |
| 「保存并加密密钥」 | 把三个环节的厂商/模型选择、`BaseUrl`、密钥写入 `%AppData%\ChibiAnimeStudio\vendors.json`，密钥字段用 DPAPI 加密；成功后弹窗提示。 |

> 三个环节的厂商下拉切换、主题切换也会自动保存配置，不一定要点「保存并加密密钥」。

### 4.3 左侧设定区

| 控件 | 作用 |
| --- | --- |
| 「上传 / 替换」按钮 | 打开文件选择框，过滤器为 PNG / JPG / JPEG / WEBP。 |
| 图片拖放区 | 支持把图片文件直接拖入；只接受 `.png`、`.jpg`、`.jpeg`、`.webp` 四种扩展名。 |
| 「Q版动漫画风预设」下拉 | 提供 4 种画风提示词，作为生图与生视频的固定前缀。 |
| 「故事剧本 / 创意描述」文本框 | 多行输入，默认带一段示例文本；内容会随快照保存并在下次启动时恢复。 |

画风预设原文（会原样拼进接口提示词）：

| 序号 | 预设内容 |
| --- | --- |
| 1（默认） | `日系二头身萌系 (chibi anime, clean lineart, soft cel shading)` |
| 2 | `绘本水彩Q版 (chibi watercolor storybook, warm lighting)` |
| 3 | `3D盲盒手办风 (3d blind box chibi toy, clay render, studio light)` |
| 4 | `国风 Q版水墨萌系 (chinese style chibi, soft ink wash, pastel palette)` |

### 4.4 右侧监视器

| 控件 | 作用 |
| --- | --- |
| 预览区域 | 未选中分镜时显示「暂无预览画面」；选中时间轴卡片后显示该镜关键帧。 |
| 「▶ 播放成片」 | 在预览区内置播放器（MediaElement）中播放**本次运行中最近导出的成片**；重启后需要重新导出才会记录路径。 |
| 「■ 停止」 | 停止成片播放。 |
| 成片路径文字 | 导出成功后显示「成片: 完整路径」。 |

### 4.5 分镜时间轴

每个镜头是一张卡片，显示镜头编号（`镜头 #01`）、状态标签、关键帧缩略图、场景提示词、台词和时长（形如 `4.0s`）。点击卡片可在右侧查看关键帧。

卡片右键菜单只有一项：「清除本镜缓存并设为待重绘」——删除该镜的 `shot_XX.png`、`shot_XX.wav`、`shot_XX.mp4`，状态改为「待重绘」，随后点「② 生成全片素材」就只会重新生成这一镜。

状态标签取值：`待生成`、`生图中...`、`配音中...`、`生视频中...`、`已完成`、`待重绘`；从快照恢复时根据文件存在情况标记为 `已完成(缓存)` 或 `待生成视频/配音`。

### 4.6 状态栏

左侧文字显示当前步骤提示，右侧进度条按「已完成镜头数 / 总镜头数」推进（导出成片时按 FFmpeg 阶段推进）。启动无操作时为「就绪 · 请上传人物原型图并拆解分镜」。

---

## 五、参数与配置说明

### 5.1 内置厂商默认值

| 厂商 | 类型 | 默认 BaseUrl | 默认分镜模型 | 默认生图模型 | 默认生视频模型 |
| --- | --- | --- | --- | --- | --- |
| 阿里百炼 (通义千问 + 万相) | DashScope | `https://dashscope.aliyuncs.com` | `qwen-plus` | `wanx2.1-imageedit` | `wanx2.1-i2v-turbo` |
| 快手可灵 Kling (生图/视频) | Kling AI | `https://api.klingai.com` | 不支持 | `kling-v1-5` | `kling-v1-6` |
| 硅基流动 SiliconFlow | OpenAI 兼容 | `https://api.siliconflow.cn/v1` | `deepseek-ai/DeepSeek-V3` | `black-forest-labs/FLUX.1-Kontext-dev` | `Wan-AI/Wan2.1-I2V-14B-720P` |
| 火山方舟 (豆包 / DeepSeek) | OpenAI 兼容 | `https://ark.cn-beijing.volces.com/api/v3` | `doubao-1-5-pro-32k` | `doubao-seedream-3-0-t2i` | `doubao-seedance-1-0-lite-i2v` |
| 本地 ComfyUI (零费用) | 本地工作流 | `http://127.0.0.1:8188` | 不支持 | `workflows/chibi_ipadapter_api.json` | `workflows/chibi_i2v_api.json` |

- 可灵和本地 ComfyUI 只提供图像/视频能力，把它们选作「分镜 LLM」后点「① 拆解分镜」会提示改用在线大模型。
- ComfyUI 的「模型」字段填的是 **API 格式工作流 JSON 的路径**（相对当前工作目录或绝对路径），仓库自带的 `workflows` 目录仅作占位，需要自行放入工作流文件。
- 下拉框里的模型列表只是快捷候选，可直接输入其他模型名。

### 5.2 分镜参数

分镜由对话模型输出，软件读取以下字段：

| 字段 | 含义 | 缺省值 |
| --- | --- | --- |
| `index` | 镜头序号 | 按模型返回值；缺失时 OpenAI 兼容适配器按顺序从 1 递增，百炼适配器为 0 |
| `scene_prompt` | 英文画面描述，会拼进生图/生视频提示词 | OpenAI 兼容适配器回退为原始剧本，百炼适配器为空字符串 |
| `camera_motion` | 镜头运动描述 | `轻微推镜` |
| `narration` | 中文台词/旁白，同时用于配音和字幕 | 空字符串 |
| `duration_seconds` | 预设时长（秒） | `4.0` |

- 默认提示词要求输出 3~6 个分镜（百炼适配器要求 3~5 个），实际数量取决于模型是否遵守。
- 该时长只是初值：只要 `ffprobe` 可用且配音时长大于 0.2 秒，就会改成「配音实际时长 + 0.25 秒」。
- 台词为空时不会去请求 TTS，而是按当前时长生成等长静音 WAV。

### 5.3 本地文件与缓存

| 路径 | 内容 |
| --- | --- |
| `%AppData%\ChibiAnimeStudio\vendors.json` | 厂商配置、`BaseUrl`、模型选择、主题；密钥保存在 `EncryptedApiKey` / `EncryptedSecondaryKey` 字段（DPAPI 当前用户加密）。 |
| `<程序目录>\workspace\project_state.json` | 工程快照：剧本、人物原型图绝对路径、画风提示词、分镜列表（含素材路径与时长）。 |
| `<程序目录>\workspace\shot_XX.png` | 关键帧。 |
| `<程序目录>\workspace\shot_XX.wav` | 该镜配音或静音。 |
| `<程序目录>\workspace\shot_XX.mp4` | 该镜视频片段。 |
| `<程序目录>\workspace\norm_v_XX.mp4` / `norm_a_XX.m4a` | 合成时生成的归一化画面与配音。 |
| `<程序目录>\workspace\merged_video.mp4` / `merged_audio.m4a` | 合成中间结果。 |
| `<程序目录>\workspace\subtitles.srt` | 合成时生成的字幕。 |

- `workspace` 位于程序目录下，因此程序目录必须可写。安装包默认装到当前用户目录（`%LocalAppData%\Programs\ChibiAnimeStudio`）；如果把程序手动放到 `C:\Program Files` 等受保护位置，快照与素材写入会失败。
- 密钥采用当前 Windows 账户的 DPAPI 加密，换账户或换机器后无法解密，需要重新填写 API Key。
- 删除 `workspace` 目录等于清空断点缓存；删除 `vendors.json` 会恢复默认厂商配置（密钥同时清空）。

---

## 六、使用流程

1. **启动程序**。首次启动时剧本框里带一段示例故事，时间轴为空。
2. **配置厂商**（只需一次）：展开密钥面板 → 选择厂商 → 填写 `BaseUrl`、`API Key`（可灵再填 `Secret`）→ 点「保存并加密密钥」。
3. **选择三个环节的厂商与模型**：顶部「分镜 LLM」「Q版生图」「图生视频」各选一个厂商，必要时在模型框里改写模型名。
4. **导入人物原型图**：拖拽图片到左侧方框，或点「上传 / 替换」。建议使用正面、半身、背景干净的清晰图。
5. **选择画风**并**编辑剧本**。剧本越具体，分镜提示词越稳定。
6. 点 **「① 拆解分镜」**。成功后时间轴出现若干卡片，状态为 `待生成`，状态文字提示「已生成 N 个分镜」。
7. 点 **「② 生成全片素材」**。程序逐镜执行：生成关键帧 → 生成配音并校准时长 → 生成视频片段；每个素材完成后都会保存快照，进度条按镜头推进。
   - 需要中断时点「停止」，已完成的镜头素材不会丢；
   - 某个镜头不满意时，右键该卡片选择「清除本镜缓存并设为待重绘」，再点「② 生成全片素材」，只会重做该镜。
8. 点时间轴卡片，在右侧监视器查看关键帧。
9. 点 **「③ 导出 MP4」**，选择保存位置和文件名（默认 `chibi_anime.mp4`）。合成完成后弹窗提示，路径显示在预览区下方。
10. 用 **「▶ 播放成片」** 在窗口内预览，或直接用系统播放器打开导出的文件。
11. **下次启动**会自动恢复上次的剧本、原型图与分镜；标记为 `已完成(缓存)` 的镜头在再次点「② 生成全片素材」时会被跳过。

---

## 七、各环节实现细节

### 7.1 分镜拆解

- **OpenAI 兼容厂商（硅基流动 / 火山方舟）**：`POST {BaseUrl}/chat/completions`，系统提示词要求「你是Q版动漫分镜导演，输出 JSON 数组」，用户消息包含画风与剧本，`temperature=0.7`；返回内容去掉 Markdown 代码围栏后按 JSON 数组解析。
- **阿里百炼**：走 `https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions`，模型为空时用 `qwen-plus`。
- **快手可灵 / 本地 ComfyUI**：不提供文本拆解能力，调用时直接提示改用在线大模型。

### 7.2 Q版关键帧

| 厂商 | 请求方式 | 输出节点 |
| --- | --- | --- |
| OpenAI 兼容 | `POST /images/generations`，原型图以 data URI 传入，`image_size=1280x720`；优先读 `data[0].b64_json`，否则下载 `data[0].url` 或 `images[0].url` | 直接落盘 |
| 阿里百炼 | `image2image/image-synthesis`，`function=description_edit`，`size=1280*720`，`X-DashScope-Async: enable` 后轮询任务 | `output.results[0].url` |
| 快手可灵 | `POST /v1/images/generations`，`image_reference=subject`，`aspect_ratio=16:9`，AccessKey/SecretKey 生成 HS256 JWT | `data.task_result.images[0].url` |
| 本地 ComfyUI | 先 `POST /upload/image` 上传原型图，再 `POST /prompt` 提交工作流；写入节点 `10.image`、`6.text`、`3.seed` | 节点 `9` 的 `images` |

### 7.3 图生视频

| 厂商 | 请求方式 | 输出节点 |
| --- | --- | --- |
| 硅基流动 | `POST /video/submit` 提交，`POST /video/status` 轮询 | `results.videos[0].url` / `video_url` / `output.url` |
| 其他 OpenAI 兼容 | `POST /videos/generations` 提交，`GET /videos/generations/{id}` 轮询 | 同上 |
| 阿里百炼 | `video-generation/video-synthesis`，`resolution=720P`，`prompt_extend=true` | `output.video_url` |
| 快手可灵 | `POST /v1/videos/image2video`，镜头时长大于 5 秒时请求 10 秒，否则 5 秒，`mode=std` | `data.task_result.videos[0].url` |
| 本地 ComfyUI | 同上工作流方式，写入节点 `10.image`、`6.text`、`3.seed` | 节点 `9` 的 `gifs` / `images` |

轮询节奏：云端厂商每 3 秒查询一次，最多 90 次；ComfyUI 每 2 秒查询一次，最多 300 次。超时或任务失败会中断并在弹窗中给出厂商返回信息。

### 7.4 配音与时长对齐

1. 台词为空 → 按镜头时长生成 24kHz/16bit 单声道静音 WAV。
2. 厂商类型为 OpenAI 兼容且填了 `API Key` → `POST {BaseUrl}/audio/speech`（`model=tts-1`、`voice=nova`、`response_format=wav`）。
3. 上述条件不满足或请求失败 → 调用 Windows `System.Speech` 离线合成（PowerShell 加载 `System.Speech` 程序集，使用系统默认音色）。
4. 用 `ffprobe -show_entries format=duration` 读取实际时长；大于 0.2 秒时把该镜 `DurationSeconds` 更新为「实际时长 + 0.25 秒」。

> 也就是说：音色与语速当前不可配置（云端固定 `nova`，离线用系统默认音色），镜头时长由配音长度决定。

### 7.5 成片合成

1. 逐镜归一化画面：`setpts` 按需要缩放时间轴（原始时长与目标时长差值大于 0.15 秒才缩放），`scale=1280:720` 等比缩放并补边，`fps=24`，`libx264 -crf 20`，去掉原音频。
2. 逐镜归一化配音：`apad` 补静音到镜头时长，`44100Hz` 双声道 `aac 192k`。
3. 用 concat 分别拼接视频与配音。
4. 按镜头累计时长生成 `subtitles.srt`（只写入台词非空的镜头）。
5. 最终压制：字幕样式固定为 `Microsoft YaHei`、字号 22、白色描边，`libx264 -crf 18`、`-movflags +faststart`。

> 分辨率、帧率、码率、字幕样式、编码器都是固定值，界面不提供调整入口。

---

## 八、构建与打包

### 8.1 统一脚本入口

本模块不再保留自己的 `publish.bat` / `build-release.ps1`，编译与打包统一由仓库根目录 `scripts` 完成：

```bat
scripts\Build.bat       :: 只编译（Release | Any CPU）
scripts\Package.bat     :: 编译 + 生成安装包与 zip 包
```

- `Build.bat` 用 MSBuild 重新生成整个解决方案，并逐个校验四个程序的输出，其中本模块检查 `ChibiAnimeStudio\bin\Release\net8.0-windows\ChibiAnimeStudio.exe`。
- `Package.bat` 会先调用 `Build.bat --no-pause`，再为包括本模块在内的所有模块生成安装包和免安装 zip，产物平铺在仓库根目录 `publish`。
- 版本号读取自 `ChibiAnimeStudio\ChibiAnimeStudio.csproj` 的 `<Version>`（当前 `1.0.0`），四段版本号末段为 0 时会被去掉（`1.0.0.0` → `1.0.0`）。

### 8.2 产物

| 路径 | 内容 |
| --- | --- |
| `publish\ChibiAnimeStudio_Setup_V1.0.0.exe` | Inno Setup 安装包，含程序图标，按当前用户安装 |
| `publish\ChibiAnimeStudio_V1.0.0.zip` | 免安装包，解压后直接运行 |

zip 内包含：`ChibiAnimeStudio.exe`、`ChibiAnimeStudio.dll`、`ChibiAnimeStudio.deps.json`、`ChibiAnimeStudio.runtimeconfig.json`、依赖 DLL（`AyuUI.Controll.dll`、`Newtonsoft.Json.dll`、`Markdig.dll`、`DocumentFormat.OpenXml*.dll`、`System.IO.Packaging.dll`）、`README.md`、`运行说明.txt`。

安装包特性：

- 按当前用户安装（`PrivilegesRequired=lowest`），默认目录 `{autopf}\ChibiAnimeStudio`（即 `%LocalAppData%\Programs\ChibiAnimeStudio`）；
- 开始菜单归入 `Html2Base64` 程序组，快捷方式使用程序自带 `favicon.ico`；
- “创建桌面快捷方式”为可选任务，默认不勾选；
- 安装结束后可直接勾选启动程序；
- 使用 LZMA2 压缩。

> 安装包和 zip 都**不包含** .NET 8 Desktop Runtime 和 FFmpeg，需要用户自行安装。

### 8.3 单独编译/调试

```bat
dotnet build ChibiAnimeStudio\ChibiAnimeStudio.csproj -c Release
```

输出在 `ChibiAnimeStudio\bin\Release\net8.0-windows\`，直接运行 `ChibiAnimeStudio.exe` 即可。也可以打开 `HtmlBase64Embedder.sln` 在 Visual Studio 中选择 `Release | Any CPU` 生成。

打包相关的文件：

```text
scripts\setup\ChibiAnimeStudio.iss    Inno Setup 安装包脚本
scripts\runtime-notice-chibi.txt      zip / 安装目录中的“运行说明.txt”
```

---

## 九、目录结构

```text
ChibiAnimeStudio/
├── ChibiAnimeStudio.csproj         # .NET 8 WPF 工程（版本号、图标、依赖）
├── App.xaml / App.xaml.cs          # 合并 AyuUI GenericTheme 主题资源
├── MainWindow.xaml / .xaml.cs      # 主界面、拖放上传、时间轴、流水线调度
├── StoryboardItem.cs               # 分镜模型（提示词、台词、时长、素材路径、状态）
├── VendorConfigModel.cs            # 厂商配置模型（含 DPAPI 加密字段）
├── Services/
│   ├── Providers/
│   │   ├── IAnimeAiProvider.cs         # 厂商适配器接口
│   │   ├── OpenAiCompatibleProvider.cs # 硅基流动 / 火山方舟等兼容接口
│   │   ├── AliyunDashScopeProvider.cs  # 阿里百炼（异步任务轮询）
│   │   ├── KlingProvider.cs            # 快手可灵（JWT 鉴权）
│   │   ├── ComfyUiProvider.cs          # 本地 ComfyUI 工作流
│   │   └── ProviderRouter.cs           # 按厂商类型分发适配器
│   ├── VendorConfigStore.cs        # vendors.json 读写与 DPAPI 加解密
│   ├── ProjectStateStore.cs        # 工程快照持久化与缓存状态校准
│   ├── TtsAndTimelineService.cs    # 配音合成与 ffprobe 时长探测
│   └── FfmpegComposerService.cs    # 归一化、拼接、混音、字幕压制
├── favicon.ico                     # 程序图标（也用于安装包与快捷方式）
├── workflows/                      # 本地 ComfyUI 工作流 JSON 放置位置（默认空）
└── README.md
```

---

## 十、限制与注意事项

- **不内置模型**：所有 AI 能力都来自厂商接口，需要有效的 API Key 和余额；本地 ComfyUI 需要自行准备模型与工作流。
- **分镜数量与内容不可逐条编辑**：时间轴卡片只展示提示词、台词和时长，界面不提供修改单个分镜内容的入口；想调整就改剧本后重新拆解。
- **镜头时长不可手动设定**：有 `ffprobe` 时由配音长度决定（+0.25 秒），没有 `ffprobe` 时沿用模型给的 `duration_seconds`。
- **音色不可配置**：云端固定 `tts-1` + `nova`，离线使用系统默认音色。
- **导出参数固定**：1280×720、24fps、`libx264`、字幕样式固定；竖屏或更高分辨率需要自行改造合成流程。
- **「停止」只作用于「② 生成全片素材」**：导出成片期间没有取消入口。
- **镜头素材按序号命名**：重置单个镜头会删除该序号的图片、配音与视频；重新拆解分镜会覆盖当前列表和快照。
- **导出要求每镜都有视频**：任一镜头缺少 `shot_XX.mp4` 时导出会直接报错并提示缺少文件的镜头。
- **「▶ 播放成片」只播放本次运行导出的文件**：重启后需要重新导出才能在窗口内预览。
- **深色/浅色主题只影响程序界面**，不影响成片。
- **程序目录需要可写**：快照与素材都写在 `<程序目录>\workspace`；放在受保护目录会导致保存失败。
- **密钥换账户不可用**：DPAPI 加密绑定当前 Windows 账户，重装系统、换账户或换机器后需要重新填写。
- **厂商接口变更可能失效**：适配器按各家公开接口实现，厂商调整字段或鉴权方式时需要同步修改 `Services\Providers` 下的代码。

---

## 十一、常见问题

**1. 启动后提示找不到 ffmpeg.exe / ffprobe.exe**

安装 FFmpeg，把 `ffmpeg.exe`、`ffprobe.exe` 放到 `ChibiAnimeStudio.exe` 同目录，或设置环境变量 `FFMPEG_PATH` 指向它们所在目录后重新启动。缺失时仍能生成图片、配音和视频，只是配音时长无法校准、不能导出成片。

**2. 点「① 拆解分镜」提示可灵或 ComfyUI 不支持**

可灵、本地 ComfyUI 只提供图像/视频能力。把「分镜 LLM」换成阿里百炼、硅基流动或火山方舟。

**3. 拆解失败，弹窗里是厂商返回的 JSON**

常见原因是 API Key 错误、模型名不存在、余额不足或网络不可达。检查密钥面板中的 `BaseUrl` 与模型名，必要时先用厂商控制台验证。

**4. 配音听起来是系统机器人音**

说明当前厂商不是 OpenAI 兼容类型、没有填 API Key，或云端 TTS 请求失败，程序已回退到 Windows 内置语音。换用兼容 OpenAI 的厂商并填好 Key 可使用云端音色。

**5. 关闭程序后再打开，剧本和分镜还在，但某个镜头的素材重新生成了**

快照记录的是绝对路径。如果移动或删除了 `workspace` 里的素材文件，启动时缓存校验会把这些镜头标记为待生成，再次点「② 生成全片素材」就会重做。

**6. 导出失败，提示缺少视频文件**

先用「② 生成全片素材」补齐所有镜头的 `shot_XX.mp4`。只有关键帧或没有配音的镜头都会阻止导出。

**7. 安装包安装后运行报缺少 .NET**

安装 .NET 8 Desktop Runtime。安装包与 zip 都是框架依赖发布，不包含运行时。

**8. 安装后无法保存工程或提示写入失败**

安装目录默认在当前用户目录下，通常可写。如果手动把程序放到 `C:\Program Files` 或只读介质，`workspace` 写入会失败，请改放到用户目录。

**9. 重装系统或换电脑后密钥失效**

DPAPI 加密与 Windows 账户绑定，属于预期行为，重新填写 API Key 并点「保存并加密密钥」即可。

**10. 打包脚本提示找不到 ISCC.exe**

安装 Inno Setup 6（默认路径 `C:\Program Files (x86)\Inno Setup 6`），然后重新运行 `scripts\Package.bat`。

---

## 十二、许可证

本模块随仓库使用 MIT License，详见仓库根目录的 `LICENSE` 文件。
