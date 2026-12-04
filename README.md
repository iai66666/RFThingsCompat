# 随机数预测：尖塔琐事兼容（RFThingsCompat）

中文 | [English](README.en.md)

把 [RandomForeseer（随机数预测）](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952) 的"预知随机结果"能力，
接到 [尖塔：琐事（STS2_Things）](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944) 新增的卡牌、药水、事件与小游戏上。

steam：https://steamcommunity.com/sharedfiles/filedetails/?id=3850105158

> 这是一个**兼容补丁**，只承担"桥"的职责：把尖塔琐事的随机语义翻译成随机数预测模组（或游戏本体）已有的调用。
> 代码AI成分100%，包括本md的大部分在内都由ai编写，我只负责了测试、纠错、提供实现思路，可能会有很多冗余问题。

- 目前仅支持游戏版本：**0.114.0**（public beta）
- 本模组版本：**0.1.1**
- 依赖：RandomForeseer ≥ 0.17.1、STS2_Things ≥ 2.1.2
- 纯 DLL 模组（无 pck），`affects_gameplay: false`

## 做了什么？

RandomForeseer 只对原版内容做预测。
尖塔琐事新增的内容在它眼里是未知类型，于是完全没有提示。

本模组把这些内容接进它的预测体系，行为与原版内容保持一致：

| 内容 | 效果 |
|---|---|
| 事件选项 | 悬停显示这次会随机到的**卡牌 / 药水 / 遗物本体**（与原版事件的呈现方式相同） |
| 变形与选牌 | 选项阶段给出可能结果组；进入选牌界面后逐张悬停显示"这张会变成什么" |
| 卡牌 | 墨染 / 失明 的费用随机（覆盖全部 840 个卡牌类型）+ 粘性蜂蜡的加费目标 |
| 药水 | 熵减的手牌变换结果；同炉暖酿、炽血烈酒的抽牌预测 |
| 遗物 | 发烫的蜡封匣（会开出的稀有遗物）、冷蜡包裹（会升级的 2 张牌） |
| 小游戏 | 暗渠货栅透视；古林落籽盘=局内落点高亮 |

完整清单见 [docs/覆盖清单.md](docs/覆盖清单.md)，实现原理见 [docs/实现说明.md](docs/实现说明.md)，这些文档没有经过人类校对可能有错误。

## 安装

1. 安装依赖模组：**RandomForeseer**、**RitsuLib**（RandomForeseer 的依赖）、**尖塔：琐事**。
2. 把 `RFThingsCompat.dll` 和 `RFThingsCompat.json` 放进
   `<Slay the Spire 2>/mods/RFThingsCompat/`，或在创意工坊订阅。
3. 启动游戏，在模组列表里启用它。

启动日志里应出现：

```
[RFThingsCompat] 已把 N 个事件预测注册进 RandomForeseer 的注册表（由它调度与排序）。
[RFThingsCompat] 初始化完成：已登记事件预测 N 项、卡牌预测 M 项、药水预测 K 项。
[RFThingsCompat] 类型自检：事件 N/N、卡牌 M/M、药水 K/K、遗物 R/R 可在运行时程序集中找到。
```

若缺少 RandomForeseer，模组会退回到自带的悬浮提示注入路径。

## 从源码构建

需要 .NET 9 SDK 与已安装的游戏。

```powershell
.\Tools\build.ps1 -GameDir "<Slay the Spire 2 目录>"           # 只编译
.\Tools\build.ps1 -GameDir "<Slay the Spire 2 目录>" -Deploy   # 编译并部署到 mods/
```

详细说明（含"工作区 global.json 钉版本导致 dotnet 解析失败"这类常见坑）见 [docs/构建与测试.md](docs/构建与测试.md)。

## 设计原则

1. **只读**：预测路径不调用任何会写游戏状态的方法。
2. **桥优先**：能用 RandomForeseer 或游戏本体的函数就不用自己写；只有候选池被尖塔琐事改写的地方（例如盲蟹的无色池、暖王的 StableShuffle）
   才做一次等价重放，并在代码里注明原因。
3. **展示硬约束**：除「后室 · 寻找出口」外，**不输出任何自定义文字**——信息一律由卡牌/药水/遗物提示本体表达。
   全工程只有 `Predictions/BackroomsNote.cs` 一处能造文字。
4. **错误不扩散**：所有预测器都包在 try/catch 里，取不到数据就返回空集合，不影响游戏与随机数预测本体。

## 已知限制

- 需要玩家先做选择才知道结果的选项（窄门「移除」、拼接亭「改装」的候选池、虚荣天平「以血代砝码」），
  只能给出"可能的集合"或依赖选牌界面的逐卡预览。
- 小游戏里的玩家操作（爪机夹取、弹珠投落时机）属于操作而非随机，只在能确定性重放的地方做预测。
- 遗物抓袋的多人兜底队列读不到；那种情况下不出遗物提示（不报错）。
- 多人局以事件主人（`model.Owner`）的视角预测。

## 问题反馈

可以在steam创意工坊本模组的评论区反馈，也可以在GitHub上提交issue，我有时间会进行处理。

## 致谢

- [RandomForeseer（随机数预测）](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952)：本模组的预测能力全部建立在它的实现之上
- [尖塔：琐事（STS2_Things）](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944)：被兼容的内容来源
- [RitsuLib](https://steamcommunity.com/workshop/filedetails/?id=3747602295)、[BaseLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3737335127)：模组加载与框架支持
- [一个直接交给 ai就可以开始制作《杀戮尖塔2》模组的工作区。](https://steamcommunity.com/sharedfiles/filedetails/?id=3813511203)使用了该模组提供的agent工作区

## 许可

代码以 MIT 许可发布（见 `LICENSE`）。模组内不含任何游戏原始资源；预测展示使用游戏与 RandomForeseer 提供的运行时提示。

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
