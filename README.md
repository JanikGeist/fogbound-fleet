# Fogbound Fleet

A turn-based naval duel in the sea fog, against the AI or 1v1 online. Made with [s&box](https://sbox.game).
Play it: [sbox.game/gamesandmore/fogbound_fleet](https://sbox.game/gamesandmore/fogbound_fleet)

## Found a bug, or have an idea?

[Open an issue](../../issues/new/choose). For bugs, tell us what you did, what happened and whether you played online or against the AI.
A screenshot helps a lot. English and German are both fine.

## What's in here

The source code of the released game, one update per release. Development happens in a private repository, so pull requests can't be merged here.
Please open an issue instead.

| Folder | Contents |
|---|---|
| `Code/Core` | The rules, the AI and the online fairness protocol, without any engine code |
| `Code/Game`, `Code/Presentation`, `Code/UI` | Match flow and online play, ships and sea, menus |
| `Assets` | Models, shaders, scenes, texts, radio voices and music |
| `tests` | Unit tests of the engine-free parts: `dotnet test tests/Schiffe.Core.Tests` (.NET 11) |

**The sound effects are missing on purpose.** They are mixed from licensed recordings that may be used in the game but not passed on as files.
A project opened from this repository is therefore mostly silent. Comments that mention `docs/`, `tools/` or an ADR refer to notes that aren't published.

## Licence

All rights reserved, see [LICENSE](LICENSE). Third-party material: [CREDITS.md](CREDITS.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
