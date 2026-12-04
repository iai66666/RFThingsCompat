# Random Foreseer: STS2_Things Compatibility (RFThingsCompat)

[中文](READNE.md) | English

Bridges the "foresee the random outcome" capability of [RandomForeseer](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952)
into the cards, potions, events and mini-games added by [尖塔：琐事 (STS2_Things)](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944).

Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3850105158

> This is a **compatibility patch**. It only acts as a bridge: it translates the random semantics of STS2_Things into the calls
> RandomForeseer (or the base game) already provides. It does not reimplement random prediction, and it never modifies STS2_Things itself.
>
> Disclosure: the code is 100% AI-written, including most of this document. My role was testing, correcting mistakes and deciding
> the approach. Expect some leftover redundancy.

- Supported game version: **0.114.0** (public beta)
- Mod version: **0.1.1**
- Requires: RandomForeseer ≥ 0.17.1, STS2_Things ≥ 2.1.2
- DLL-only mod (no pck), `affects_gameplay: false`

## What it does

RandomForeseer only predicts base-game content. Everything added by STS2_Things is an unknown type to it, so it shows no
prediction at all. This mod feeds those types into its prediction pipeline so they behave exactly like base-game content:

| Content | Prediction |
|---|---|
| Event options | Hovering reveals the actual **card / potion / relic** this option will roll, rendered the same way as base-game events |
| Transforms and card selection | The option shows the set of possible results; once you enter the selection screen, hovering a card shows what that card will become |
| Cards | Random energy cost from Abyssal Ink / Lantern Blindness (covers all 840 card types) + the card that Sticky Beeswax will tax |
| Potions | Hand-transform results for Entropy Reduction; draw prediction for Hearthside Brew and Scalding Draught |
| Relics | which rare relic a Hot Wax Parcel will open, and which two cards a Chilled Wax Parcel will upgrade |
| Mini-games | Bilge Sweep clairvoyance (covered tiles become semi-transparent); Forest Plinko landing-bin highlight |

The full list lives in [docs/覆盖清单.md](docs/覆盖清单.md) (Chinese), and the implementation notes in
[docs/实现说明.md](docs/实现说明.md) (Chinese). Those documents were not human-proofread and may contain mistakes.

## Installation

1. Install the dependencies: **RandomForeseer**, **RitsuLib** (required by RandomForeseer) and **STS2_Things**.
2. Drop `RFThingsCompat.dll` and `RFThingsCompat.json` into
   `<Slay the Spire 2>/mods/RFThingsCompat/`, or subscribe on the Steam Workshop.
3. Start the game and enable the mod in the mod list.

The startup log should contain:

```
[RFThingsCompat] 已把 N 个事件预测注册进 RandomForeseer 的注册表（由它调度与排序）。
[RFThingsCompat] 初始化完成：已登记事件预测 N 项、卡牌预测 M 项、药水预测 K 项。
[RFThingsCompat] 类型自检：事件 N/N、卡牌 M/M、药水 K/K、遗物 R/R 可在运行时程序集中找到。
```

(The messages are Chinese: "registered N event predictions into RandomForeseer's registry", "initialization complete",
"type self-check".) If RandomForeseer is missing, the mod falls back to its own hover-tip injection path.

## Building from source

Requires the .NET 9 SDK and an installed copy of the game.

```powershell
.\Tools\build.ps1 -GameDir "<Slay the Spire 2 directory>"           # build only
.\Tools\build.ps1 -GameDir "<Slay the Spire 2 directory>" -Deploy   # build and deploy to mods/
```

See [docs/构建与测试.md](docs/构建与测试.md) (Chinese) for details, including the usual trap where a parent
`global.json` pins a .NET SDK version that is not installed.

## Design principles

1. **Read-only.** The prediction path never calls anything that writes game state (`*Cmd`, `CreateCard`,
   `PullNextRelicFromFront`); relics are peeked at the head of the grab bag and RNG streams are only ever cloned.
2. **Bridge first.** If RandomForeseer or the base game already has a function for it, use that. Transform prediction,
   random upgrade/downgrade, relic grab bags, curses and card rewards all reuse existing implementations. Only where the
   candidate pool is rewritten by STS2_Things (the colorless pool of Blind Crab, StableShuffle in Warm Royal Cell) does the mod
   replay the equivalent steps itself, with the reason documented in code.
3. **Hard display rule.** Except for the "search for the exit" option of Backrooms — whose result is "how many more searches
   you need", with no model to carry it — the mod emits **no custom text at all**. Information is carried by card, potion and
   relic tooltips only; `Predictions/BackroomsNote.cs` is the single place that can create text.
4. **Errors stay contained.** Every predictor is wrapped in try/catch and returns an empty set when data is unavailable,
   so a failed prediction can never affect the game or RandomForeseer itself.

## Known limitations

- Options whose outcome depends on a choice made later (Narrow Gate "remove", the candidate pool of Splice Booth "rewire",
  Scales of Vanity "blood weight") can only show a set of possibilities or rely on the per-card preview inside the
  selection screen.
- Player input in mini-games (claw positioning, drop timing) is skill, not randomness; prediction is only offered where the
  result can be replayed deterministically.
- The multiplayer fallback queue of the relic grab bag cannot be read; in that case no relic is shown (and nothing breaks).
- In multiplayer, predictions use the event owner's perspective (`model.Owner`).

## Feedback

Comment on the Steam Workshop page or open an issue on GitHub. I will look at it when I have time.

## Credits

- [RandomForeseer](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952) — every prediction in this mod is built on top of its implementation
- [尖塔：琐事 (STS2_Things)](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944) — the content being made compatible
- [RitsuLib](https://steamcommunity.com/workshop/filedetails/?id=3747602295), [BaseLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3737335127) — mod loading and framework support
- [A workspace you can hand straight to an AI to start making Slay the Spire 2 mods](https://steamcommunity.com/sharedfiles/filedetails/?id=3813511203) — this mod was developed with its agent workspace

## License

Released under the MIT license (see `LICENSE`). The mod contains no original game assets; predictions are rendered with the
runtime tooltips provided by the game and by RandomForeseer.

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
