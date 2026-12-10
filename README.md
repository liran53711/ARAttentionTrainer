# ARAttentionTrainer — AR 注意力引导系统

> 南京大学 2026 年度大学生创新训练计划「面向孤独症儿童的社交融合系统」核心软件
> 项目周期：2026 年度｜结题版本：v1.0（2026-12-10）｜目标平台：Meta Quest 3

## 这是什么

一个跑在 **Meta Quest 3 混合现实眼镜**上的训练应用。

孩子戴上眼镜上课时，系统用眼镜前置摄像头实时看着周围的大人（老师/家长），
并有一个**卡通小精灵**在孩子的真实视野里飞来飞去「陪着」他：

- **开局** → 小精灵先出现在**视野中央**挥手打招呼，再在视野中央「左右前后停停飞飞」+ 语音吸引；
  孩子转头后精灵会跟到**当前**视野中心；飞扑一次说一句、每 15 秒换个表情，
  引导孩子抬头/转头去找老师；
- 孩子**第一次看到老师** → 在老师位置放下**世界锚点**，进入"看老师"状态；
  **此时不生成星路**；精灵贴在老师人体检测框的右上角外侧，不遮挡老师；
- 孩子**看着老师** → 老师头周开始积累**进度星**（每 2.5 秒一颗），
  集满 8 颗触发**流星雨 + 庆典**，奖励结束后自动开始下一轮（星星归零继续累计）；
- 孩子**看过老师后又移开视线** → 小精灵触发"找老师"语音、飘进孩子视野、手指老师方位；
  当**老师锚点已建立且老师检测已连续丢失 ≥3 秒**时，用老师锚点 + 当前视野锚点
  铺一条指向老师的**星路**；老师重新被检测到星路**立即收起**；
- **老师/旁边人讲话** → 小精灵进入**倾听态**（最终版为扶耳动作），**完全不插话**；
  讲话结束约 0.5 秒后才恢复语音；
- 全程**小精灵绝不消失**——它像一个小伙伴，用"寻找 → 陪伴 → 指路 → 奖励"的循环，
  帮孩子一点点养成"看对方"的注意力习惯。

这套思路参考了 MIT 背景的 Empowered Brain（Face2Face）项目，并针对课堂场景做了改进。

## 技术全景（一张图读懂）

```
              ┌──────────────── 眼镜前置摄像头 ────────────────┐
              │                                               │
        ┌─────▼─────┐   ┌──────────┐   ┌──────────────┐
        │ YOLOv9    │   │ BlazeFace│   │ SelfieSeg    │   两个在用；分割模型
        │ 检测"人"  │   │ 检测"脸" │   │ 已停用       │   2026-11-18 删除
        └─────┬─────┘   └────┬─────┘   └──────────────┘   （不再挂载）
              └──────┬───────┴
                     ▼
        ┌────────────────────────┐   ┌──────────────────┐
        │ 逻辑大脑（纯代码）      │   │ 麦克风语音检测   │
        │ · 老师在哪、孩子在不在看 │◄──┤ 判断老师是否在讲话│
        │ · 注视累计 / 人脸居中计时│   └──────────────────┘
        └───────────┬────────────┘
                    ▼
        ┌────────────────────────┐
        │ 小精灵（3D 模型+动画）  │ 状态机驱动：
        │ 引导 / 陪伴 / 倾听 /    │ 引导→陪伴→落星→流星雨
        │ 反馈 / 庆典 + 特效      │ + 语音&音效&星尘路&情绪泡泡
        └────────────────────────┘
```

小知识：AI 模型通过 **Unity Sentis**（Unity 官方的模型运行库）在眼镜本地运行，
**不需要联网**，摄像头画面也不上传。

## 组员快速上手

### 只想看看项目 / 改文档
不用装任何软件，从本 README 和 `docs/` 开始读就行（文档导航见文末）。

### 想运行起来看效果（电脑上预览）
1. 安装 **Unity Hub** + **Unity 6000.4.3f1**（安装时勾选 Android Build Support）
2. Unity Hub → Add → **Add project from disk** → 选中本文件夹
3. 打开后双击场景 `Assets/Scenes/DevEditor.unity` → 点 Play
   （场景缺失时：菜单栏 **ARAttention → Dev → Create DevEditor Scene** 重建）
4. 电脑端没有眼镜，用键盘操作：**K** = 切换"孩子在注视"，**L** = 切换"老师在讲话"，**R** = 重置会话

### 想装到 Quest 3 上（真机）
1. Quest 3 用 USB 连电脑（开启开发者模式），确认 `adb devices` 能看到设备
2. （首次或场景缺失时）菜单栏 **ARAttention → Device → Create Device Scene** 重建真机场景
3. 命令行打包（暂无一键菜单，在工程根目录执行，Unity 路径换成你自己的）：
   ```bash
   # 调试版：带识别框/数据面板/显式锚点/AX 切档
   "<Unity安装路径>\Editor\Unity.exe" -batchmode -quit -projectPath "<本工程路径>" -executeMethod BuildScript.BuildDevice

   # 上线版（最终 Release）：无识别框/数据面板/显式锚点/AX 调试输入，非 Development 构建
   "<Unity安装路径>\Editor\Unity.exe" -batchmode -quit -projectPath "<本工程路径>" -executeMethod BuildScript.BuildDeviceProduction
   ```
   产物：调试版 `Builds/ARAttention-device.apk`；上线版 `Builds/ARAttention-release.apk`
4. 安装到眼镜（adb 在 Unity 安装目录的 `PlaybackEngines/AndroidPlayer/SDK/platform-tools/` 下）：
   ```bash
   adb install -r -g Builds/ARAttention-release.apk   # 上线版
   ```
5. 在眼镜里**拿起手柄**启动应用（Horizon 系统要求必须拿手柄）；上线版启动后不需要再按手柄

## 目录结构（哪里放着什么）

| 路径 | 内容 |
|------|------|
| `Assets/Scripts/Core/` | **总装胶水层**：M3DebugDriver、**AttentionFlowLogic（唯一主流程状态机）**、经验参数（ExperienceSettings） |
| `Assets/Scripts/Detection/` | AI 模型运行器（人体/人脸检测）+ 解码 |
| `Assets/Scripts/Tracking/` | 目标跟踪（锁定"老师"这个人并平滑他的位置） |
| `Assets/Scripts/Gaze/` | 注视判定（孩子在看哪个方向） |
| `Assets/Scripts/UI/` | 小精灵的可视化（3D 模型、特效、情绪泡泡）+ 调试面板 |
| `Assets/Scripts/FrameSource/` | 摄像头画面接入 |
| `Assets/Scripts/Audio/`、`Vad/` | 语音提示 / 麦克风说话检测 |
| `Assets/Scripts/Logging/` | 会话数据记录（双眼见闻都被记下来供分析） |
| `Assets/Tests/EditMode/` | 单元测试（**121 个**，改代码后必须全绿） |
| `Assets/Art/IP/` | **美术资源**：精灵模型、贴图（清单见 `docs/assets-index.md`） |
| `Assets/Models/` | AI 模型文件（.onnx / .sentis） |
| `Assets/Scenes/` | Device（真机）、DevEditor（电脑调试） |
| `docs/` | 文档（设计/计划/实测/资产清单，导航见 `docs/README.md`） |

## 各角色怎么参与

### 🎨 美术组
- 改精灵模型：从交付包 `source/CH_Sprite_master.blend` 改 → 重新导出 FBX → 覆盖 `Assets/Art/IP/CH_Sprite.fbx`
- 改特效/贴图样式：改 `docs/design/*.html` → 截图导出 PNG → 覆盖 `Assets/Art/IP/` 同名文件
- 资源清单与说明：`docs/assets-index.md`

### 🧪 测试组
- **模拟测试机**（不用眼镜，把 20 分钟课堂剧本演一遍验证逻辑）：
  Unity 菜单 或命令行 `-executeMethod M3SimHarness.Run`（3 个随机种子必须全绿）
- **单元测试**：Unity 菜单 Window → General → Test Runner → EditMode → Run All
- 真机测试清单与观察要点：`docs/test-video-guide.md`

### 📝 文档/其他
- 想看设计意图和每个参数怎么定的 → `docs/specs/2026-10-07-ar-attention-design.md`
- 提出改进意见 → 项目群里说，或写进对应文档

## 结项版本（2026-12-10）

### ✅ 已完成

- **完整主流程（v10.1，唯一 `AttentionFlowLogic` 状态机）**：
  - `FirstSearch`：精灵在**当前视野中央**出现、挥手打招呼 → 「左右前后停停飞飞」；
    转头后跟回当前视野中心；每飞扑一次触发一句语音（7 句轮换 + 10s 兜底），表情 8 组轮换（15s / 回中到达）；
  - `Watching`：第一次真正看向老师时放下世界锚点；精灵贴在**老师人体检测框右上角外侧**（不遮挡老师，
    首次看到时直接吸附）；看着老师时累计星；集满 → 奖励 → 下一轮自动从 0 开始；
  - `GuidingBack`：看过老师后移开视线才触发——精灵飘进视野、手指老师、语音一次；
    星路 = 老师锚点 + 当前视野锚点；看回来 **立即收路**；
  - **星路显示定稿规则（2026-12-01）**：老师锚点已建立 **且 老师检测连续丢失 ≥3 秒** 才显示；
    老师一重新被检测到立即收起（防注视时闪现）；参数 `stardustPathTeacherLostSeconds = 3`；
  - **表情泡泡**固定在精灵正面右上角（观察者视线局部系），与精灵刚性同步，不再遮脸；
  - **指路手臂**旋转限幅（≤100°）并在老师位于身后时抬向前上方，避免手臂穿模"消失"；
  - 语音空间声源跟随精灵；被外界讲话挡住时，"找老师"语音会在静默后补播一次。
- **端侧 AI 与空间理解**：YOLOv9 人体检测 + BlazeFace 人脸检测 + VAD 语音活动检测，
  Unity Sentis 本地推理（真机实测约 **190ms/次、72fps**），图像与音频不上传；
  MRUK 房间数据 + 运行时世界锚点（看到时平滑跟随、丢失时冻结）。
- **体验与内容**：8 个 3D 动作（IdleFly/GuideFly/CompanionIdle/AppearFly/HappyFeedback/Peek/Point/Wave）、
  15 张完整表情泡泡、星路（星点/中心线/彗星）、进度星环与流星雨庆典、空间语音与音效；
  无边界 MR（`BOUNDARYLESS_APP` + custom main manifest），避免课堂 Guardian 打断。
- **质量**：EditMode **121/121** 通过（2026-12-10 最终复核）；模拟测试机 20 分钟 × 3 种子
  **全绿**（2026-12-10，星路断言已同步"老师丢失 ≥3s"规则）；讲话期间精灵语音播放数 = **0**。
- **最终交付**：Release APK（约 100MB，包名 `com.nju.arattention.prod`，显示名「ARAttention 正式」）
  已构建并安装到 Quest 3；构建命令 `BuildScript.BuildDeviceProduction`。

### 已知限制 / 后续可迭代

- 未开展儿童受试者实测（受伦理审批与学校排期限制），干预效果目前以工程验证与仿真为主；
  成果形态为软件、结项报告与调研/文献，无论文、软著与专利产出。
- 未实现 ASR（仅 VAD 判断是否讲话）；三档干预为手动切换；`Listen`（扶耳倾听）3D 动作待美术交付，
  当前用 `IdleFly + Curious` 回退。
- Quest 3 无眼动追踪，"是否在看"用头姿几何代理，精度有限。
- SelfieSeg 实例分割在真机出现蓝色伪影，已于 2026-11-18 从运行链路移除（模型文件保留）。

---

## 文档导航

| 想去哪 | 看这个 |
|---|---|
| 全部文档索引 | `docs/README.md` |
| 设计文档（为什么这样做） | `docs/specs/2026-10-07-ar-attention-design.md` |
| 建模与贴图清单 | `docs/assets-index.md` |
| 测试视频/真机检查指南 | `docs/test-video-guide.md` |
| Git 使用指南（组员必读） | `docs/git-guide.md` |
| 模型交付要求（给美术） | `docs/specs/2026-10-10-ip-3d-model-requirements.md` |
| 扶耳倾听动作需求（给美术） | `docs/specs/2026-10-24-listen-animation-requirements.md` |
| 精灵语音清单（按状态） | `docs/specs/2026-10-25-voice-cue-map.md` |
| 精灵表情关键词/做图需求 | `docs/specs/2026-11-24-ip-expression-keywords.md` |
| 动效素材需求（给美术） | `docs/specs/2026-10-20-flipbook-effects-requirements.md` |
| 2026-10-24 真机问题与修复计划 | `docs/specs/2026-10-24-attention-guide-issues.md`、`docs/plans/2026-10-24-attention-guide-fixes.md` |
| 里程碑计划与实测记录 | `docs/plans/`、`docs/measurements/` |
