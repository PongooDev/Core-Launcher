# Corey, the mascot

Everything in `src/Core.Launcher/Assets/Corey` is made by `python tools/corey/build.py` (plain Python 3, no packages). Don't edit those files by hand.

## A look for a new season
1. Draw it in `tools/corey/pieces.py` as text: `hat(...)`, or `piece(name, slot, anchor, z, drawing)`. The comment at the top of that file gives the
   places of his head, eyes, mouth and hand. Several frames = `(milliseconds, drawing)` each.
2. Add one row to `LOOKS` in the same file: `'s16': ('Name', 'season', {'season': 16}, ['yourpiece'], 'idle')`.
3. If you like, a small idle in `tools/corey/seasons.py` as `A['idle_s16']`, and its name in the row.
4. Run `build.py`, then `overview.py <some folder>` and look at `looks-dark.png` and `looks-light.png`. Optional: `discord.py <some folder>` for the Discord picture.

The launcher takes it from there: `Wardrobe.SeasonOf` reads the season from the build's version (its first number), so nothing else has to change.

Only a new season gets a look, not every build of it. Corey must stay Corey: the green C, the mouth gap, his eyes and the black and blue outline stay
visible. `build.py` stops if a piece fills the mouth gap or covers too much green. Never copy a game character's drawing.

Never mirror him in the launcher: mirrored he is no C. Left has its own drawings (`walk_left`, `point_left`).

## What he does
- Drawings: `anims.py` (walking, sitting, dancing), `bus.py` (his bus and the clouds it flies past), `trips.py` (riding it, glider, throw, petting, eyes), `drops.py` (held, let go, sitting on the ground, small
  idles), `pastimes.py` (headphones, fishing, ramp, chest, bush, peeking, campfire). `overview.py` draws each as a strip.
- When: rules without a screen, with tests in `TricksTests` and `CoreyTests`: `CoreyMind` (idles), `Sitting` and `Drops` (`CoreyRest.cs`), `Pastimes`,
  `Flights`. `LiveCorey` and its parts (`LiveCorey.*.cs`) carry them out on the one clock.
- Something that needs more room than he does says how much (`Pastime`); it is done only where that covers nothing. A new one also goes into
  `LiveCorey.IsPastime`, or news and bubbles don't end it.
- The start of a game (`LiveCorey.Trips.cs`): the bus lands, he hops in, it lifts off and flies on the spot past the clouds (`SkyView`) until the game's own
  window is there (`GameWindows`; the engine's splash is not it), then it takes off. A start that fails lands it again. Pictures of it, 20 a second, and what
  it costs: `CoreyPictures` with `CORE_PICTURES=<folder>` and `CORE_PICTURES_ONLY=bus` (`CORE_PICTURES_COST=1`: only the cost).
