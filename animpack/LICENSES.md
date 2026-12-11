# Where her Lethal Company moves come from

This pack carries no clip of its own. Every row plays one of the companion engine's compiled-in
GAME MOVES, `builtin:nayu-anims/<file>` (astra-companion `src/config/builtin/anims.rs`; each file's
source and licence in `src/config/builtin/animations/game-moves.LICENSE.txt` there).

| File in the engine | Clips in it | Source | Licence |
|---|---|---|---|
| `ual_work.glb` | `Farm_Harvest`, `Walk_Carry_Loop` | Quaternius, *Universal Animation Library 2*, Standard (free) download | CC0 1.0 (public domain) |

Quaternius: <https://quaternius.com/packs/universalanimationlibrary2.html>.

The pack itself, its `animpack.toml`, is this repository's own text under its MIT licence. It plays
only on an engine that has the game moves; an older engine reports each `builtin:` file it does not
have, and those rows do not play.
