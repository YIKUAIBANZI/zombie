# 桥头手感原型（Unity）

对应 `docs/09-拿起来就能用.md` 最后一节「第一次试手感」：先搭桥坡、一段河滩、一个取水点，只放车、水桶、喇叭和锅。Unity 工程在仓库的 `unity/` 目录，这份说明只讲怎么跑、在哪儿调、还差什么。

## 现在能做什么

- **第一人称**：WASD 走，Shift 跑，空格跳，鼠标看。Esc 放开鼠标，点画面重新锁定。
- **三个动作**：E 伸手（拿东西、握车把、再按一次松开车把）；左键用手里这件；右键点一下放下，能扔的东西长按蓄力再松开扔。对着朝上的表面会出现淡淡的落点。
- **手和腰**：手里一件，腰上挂两件小物，滚轮换着拿。桶和车把占双手。拿新东西时手里的小件自动挂到腰上；满了会提示先丢一件。
- **红喇叭**：捏一下很响，半径 38 米内的丧尸往声音那儿走。
- **平底锅**：向前挥。敲路牌、栏杆、水塔很响（招丧尸），敲木头闷一点，拍丧尸把它拍倒几秒。河滩小路上的松木板敲两下就倒。
- **水桶**：对着水塔下的水槽或站在河岸边，左键装水；离开水源按住左键喝。满桶 12 公斤，空桶会被一脚踢飞。
- **手推车**：握住车把走动就推拉。车只有很小的滚动阻力，所以坡上会自己溜；车太沉或拉开太远会脱手。车后有左右两个把手，两个人各握一个力就够了。
- **丧尸占位**：桥上三只。听到声音就去声音那儿，看见人就追，贴脸抓一下把人推开（会脱手车把），走到桥边会停住。
- **联机**：FishNet，一个人开房，其他人输入 IP 加入。拿放、扔、推车、敲、丧尸都在两边同步。

场景布局：北岸是出生点，桌上放着喇叭和锅；往南过桥（桥面高 4 米，两头各一段约 12.5 度的坡）；南坡脚往西是红水塔，塔下有水槽、一辆车和两只空桶；水塔北边是河滩，河滩和南坡脚之间隔着一排篱笆，中间那块是松木板。试法就是 09 里写的：装水、把桶放上车、推回北岸，桥上有丧尸。

## 第一次在 Mac 上打开

1. **装 Unity**：在 Unity Hub 里装 **Unity 6.3 LTS**（工程写的是 6000.3.31f1，装 6000.3 的任意更新补丁也行，打开时 Hub 会问是否换版本，选继续）。只需要 Mac 构建支持，不用装 iOS / Android。
2. **确认有 git**：FishNet 是用 git 地址装的。终端里跑 `git --version`，没有就先 `xcode-select --install`。
3. **打开工程**：Hub → Add → 选仓库里的 `unity` 文件夹（不是仓库根目录）。第一次打开会下载 URP、Input System 和 FishNet，要几分钟。
   - 如果弹窗问「是否启用新的输入系统并重启」，选 **Yes**。选 No 也能跑，代码两种都支持。
4. **生成场景**：菜单栏 **城里还有人 → 生成桥头原型**。它会建好 URP 渲染设置、材质、预制体、`Assets/Prototype/Scenes/Bridgehead.unity`，并加进 Build Settings。以后改了生成器想重来，再点一次就行（手感参数不会被覆盖）。
5. **打开场景按 Play**，屏幕中间点「开房（我当主机）」。

## 两个人一起测

最省事的做法是「编辑器当主机 + 打一个包当客户端」：

1. File → Build Profiles → macOS → Build，输出到比如 `~/Desktop/TownProto/`。
2. 编辑器里 Play，点「开房」。
3. 打开打好的包，点「加入」，地址填 `127.0.0.1`。

也可以开两个包，用命令行直接进：

```bash
open -n ~/Desktop/TownProto/城里还有人原型.app --args -host
open -n ~/Desktop/TownProto/城里还有人原型.app --args -join 127.0.0.1
```

两台电脑：主机那台开房，另一台填主机的局域网 IP（系统设置 → 网络里看）。端口是 FishNet Tugboat 默认的 7770 UDP，第一次开房 macOS 可能问是否允许接入网络，选允许。

## 手感在哪儿调

全部集中在一个文件：**`unity/Assets/Prototype/Resources/ProtoTuning.asset`**（菜单「城里还有人 → 选中手感参数」可以直接选中）。Play 的时候也能改，立刻生效；退出 Play 后改动会保留（ScriptableObject 的特性），调坏了用 git 还原这个文件就行。

最常调的几组：

| 想改的感觉 | 参数 |
|---|---|
| 走跑速度、鼠标灵敏度 | 移动：walkSpeed、runSpeed、mouseSensitivity |
| 伸手距离、点按和长按的分界 | 手：reach、tapThreshold、throwChargeTime |
| 扔多远 | throwMinSpeed、throwMaxSpeed |
| 喇叭能叫来多远的丧尸 | hornNoiseRadius |
| 锅敲不同东西传多远 | panNoiseMetal、panNoiseWood、panNoiseSoft |
| 车在坡上溜得多快 | cartRollingResistance（越小越溜）、cartMass |
| 一个人拉不拉得动满车 | handleMaxForce（单个把手最大拉力）、handleBreakDistance（拉开多远脱手） |
| 满桶多重 | bucketFullMass |
| 丧尸多凶 | zombieChaseSpeed、zombieSightRange、zombieGrabPush |

键位在 `Scripts/Core/ProtoInput.cs` 一个文件里改。

## 代码结构

```
unity/Assets/Prototype/
  Scripts/Core/      输入、调参、声音（程序合成的占位音效）、噪声广播、联机入口
  Scripts/Player/    PlayerController（走跑跳看）、PlayerHands（E/左键/右键/滚轮、准星提示、界面）
  Scripts/Items/     Grabbable 基类，喇叭、锅、桶、手推车
  Scripts/World/     丧尸、松木板、取水点、生成标记
  Scripts/Platform/  平台接口（Steam 以后接这里，现在只有离线实现）
  Editor/            BridgeheadBuilder：一键生成场景和预制体
```

联网规则刻意简单：没人拿的东西由主机模拟物理；有人拿时主机把所有权交给他，他本机摆位置；松手时把位置和速度交回主机。手推车永远由主机模拟，握把的人只上报「想把把手拉到哪儿」，主机用有上限的弹簧力去拉，所以重车上坡拉不动、下坡会溜，这是物理自然出来的，不是写死的规则。场景里不直接放联网物件，而是放 `SpawnMarker`，主机开房时按标记生成，改摆放只要挪标记。

## 版本

| 东西 | 版本 | 装法 |
|---|---|---|
| Unity | 6000.3.31f1（6.3 LTS） | Unity Hub |
| URP | 17.3.0 | 随编辑器版本固定，写在 `Packages/manifest.json` |
| Input System | 1.20.2 | 写在 `Packages/manifest.json` |
| FishNet | 4.7.5 | `manifest.json` 里的官方 git 地址 `https://github.com/FirstGearGames/FishNet.git?path=Assets/FishNet#4.7.5` |
| Steamworks.NET | 未接 | 见下 |

## 还没验证的地方（请在 Mac 上留意）

写这版的云端机器装不了 Unity，所以**没有在 Unity 里真正跑过**。做过的检查：全部 C# 脚本对照 Unity 6 和 FishNet 4.7.5 源码里的真实签名写了替身接口，在新、旧两种输入模式下都编译通过；FishNet 的 RPC、SyncVar 写法逐条对过 4.7.5 源码；URP 资源的创建方式对过 URP 源码。下面这些只有打开 Unity 才知道：

- **FishNet 的代码生成**（ILPP）是否接受所有 RPC 和 SyncVar 写法。编译报错多半在这里，把报错贴给我。
- **生成器创建 URP 资源和材质**：如果打开后东西是粉红色，说明材质没吃到 URP 着色器，先确认 Project Settings → Graphics 里的渲染管线是 URP，再点一次生成。
- **中文显示**：界面用的是 Unity 自带的 IMGUI，中文靠系统字体兜底。如果提示变成方块，告诉我，换成 TextMeshPro 带中文字体。
- **手感数值**全是拍脑袋的初值：车会不会太溜、一个人到底拉不拉得动满车、喇叭半径是不是太大，都要你试过再调。
- 两个人同时扔东西、车压着人、丧尸被车撞下桥，这些边界情况没处理。

## Steam（只留了口子）

`Scripts/Platform/IPlatformService.cs` 定义了平台接口，现在只有离线实现，不需要 App ID。真正接 Steam 时的计划：

1. 在 Steamworks 后台注册应用拿 App ID（要付费、要你本人操作，到时候再一起看）。
2. 加 Steamworks.NET，写 `SteamPlatformService`：初始化、玩家名、好友邀请、Lobby。
3. 联机传输从 Tugboat 换成 FishNet 的 FishySteamworks，走 Steam 中继，朋友之间不用开端口。

在那之前，测试一律用 Tugboat 直连。

## 下一步

1. 你在 Mac 上跑通，按 09 的方法找一个人先自己摸一分钟，记下卡在哪儿。
2. 根据试玩改 ProtoTuning 和提示文案；卡在找按键就改手势和提示，大家都走同一条路就改地形和摆放。
3. 手感定下来后再加 09 里剩下的三件（撑衣杆、胶带、绷带）和「队友伸手拉一把」。
4. 用 Blender 做车、桶、喇叭、锅的低模，替换现在的方块；音效换录音（只改 `ProtoAudio.Get()`）。
5. 接 Steam（见上）。
