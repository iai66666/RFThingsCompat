# Random Foreseer: STS2_Things Compatibility (RFThingsCompat)

Bridges the "foresee the random outcome" capability of [RandomForeseer](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952)
into the cards, potions, events and mini-games added by [尖塔：琐事 (STS2_Things)](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944).

GitHub: https://github.com/iai66666/RFThingsCompat

> This is a **compatibility patch**. It only acts as a bridge: it translates the random semantics of STS2_Things into the calls
> RandomForeseer (or the base game) already provides.
>
> Disclosure: the code is 100% AI-written, including most of this document. My role was testing, correcting mistakes and deciding
> the approach. Expect some leftover redundancy.

- Supported game version: **0.114.0** (public beta)
- Mod version: **0.1.0**
- Requires: RandomForeseer ≥ 0.17.1, STS2_Things ≥ 2.1.2
- DLL-only mod (no pck), `affects_gameplay: false`

## What it does

RandomForeseer only predicts base-game content. Everything added by STS2_Things is an unknown type to it, so it shows no
prediction at all. This mod feeds those types into its prediction pipeline so they behave exactly like base-game content:

| Content | Prediction |
| --- | --- |
| Event options | Hovering reveals the actual **card / potion / relic** this option will roll, rendered the same way as base-game events |
| Transforms and card selection | The option shows the set of possible results; inside the selection screen, hovering a card shows what it will become |
| Cards | Random energy cost from Abyssal Ink / Lantern Blindness (all 840 card types) + the card Sticky Beeswax will tax |
| Potions | Hand-transform results for Entropy Reduction, draw prediction for Hearthside Brew |
| Relics | the rare relic a Hot Wax Parcel will open, and the two cards a Chilled Wax Parcel will upgrade |
| Mini-games | Bilge Sweep clairvoyance (covered tiles turn semi-transparent); Forest Plinko landing-bin highlight |

## Design principles

1. **Read-only.** The prediction path never writes game state.
2. **Bridge first.** Existing RandomForeseer / base-game functions are reused wherever possible; the mod replays steps
   itself only where STS2_Things rewrites the candidate pool (the colorless pool of Blind Crab, StableShuffle in Warm Royal Cell),
   and documents why in code.
3. **Hard display rule.** Except for Backrooms' "search for the exit" (a pure "how many more searches" answer with no model to
   carry it), the mod emits **no custom text**: all information comes from card, potion and relic tooltips.
4. **Errors stay contained.** Every predictor returns an empty set instead of throwing, so a failed prediction never affects
   the game or RandomForeseer.

## Known limitations

- Options whose outcome depends on a later choice (Narrow Gate "remove", Splice Booth "rewire" pool, Scales of Vanity
  "blood weight") can only show the possible set or rely on the per-card preview in the selection screen.
- Player input in mini-games is skill, not randomness; prediction is offered only where the result can be replayed
  deterministically.
- The multiplayer fallback queue of the relic grab bag cannot be read; no relic is shown in that case (nothing breaks).
- In multiplayer, predictions use the event owner's perspective.

## Feedback

Comment here on the Workshop page or open an issue on GitHub. I will look at it when I have time.

## Credits

- [RandomForeseer](https://steamcommunity.com/sharedfiles/filedetails/?id=3747531952) — every prediction is built on top of its implementation
- [尖塔：琐事 (STS2_Things)](https://steamcommunity.com/sharedfiles/filedetails/?id=3747607944) — the content being made compatible
- [RitsuLib](https://steamcommunity.com/workshop/filedetails/?id=3747602295), [BaseLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3737335127) — mod loading and framework support
- [A workspace you can hand straight to an AI to start making Slay the Spire 2 mods](https://steamcommunity.com/sharedfiles/filedetails/?id=3813511203) — this mod was developed with its agent workspace

[![](https://img.shields.io/badge/powered_by-dsh-4D6BFE?style=flat-square&logo=deepseek&logoColor=white)](https://github.com/deepseek-ai/deepseek-harness)
