# Battle typography

The battle UI uses English labels and bundled static TrueType fonts, independently of fonts installed on the player's computer.

- **Cinzel Decorative Regular** — magic seal initial. Source: https://github.com/google/fonts/tree/main/ofl/cinzeldecorative
- **Cinzel Decorative Bold** — ROUND SCORE / COMBO headings and score/combo numbers. Source: https://github.com/google/fonts/tree/main/ofl/cinzeldecorative
- **Barlow Bold** — retained alternate font, currently unused. Source: https://github.com/google/fonts/tree/main/ofl/barlow
- **Spectral Regular** — fallback HUD text. Source: https://github.com/google/fonts/tree/main/ofl/spectral

The debug panel uses Unity's built-in plain font and neutral flat controls. Score and combo containers have no background or rectangular border. The score uses the selected transparent celestial arc decoration.

## Crisp HUD rendering

The player-facing labels (ROUND SCORE, score, COMBO, combo, PLAYER 1/2) use TextMeshPro with `CinzelDecorative-Bold-SDF.asset`. This is a static 1024 × 1024 SDF atlas baked from the original bold font at 96 points, with 12 pixels of padding. The labels have no legacy `Shadow` component; captions use 22 points in solo mode and 20 points in the compact dual layout. Each player has independent text values, and numbers shrink only when needed to fit long values. The score ornament remains a separate transparent texture.

Generate the asset with `PVE Environment/Common/Prepare Crisp HUD Font` after importing TMP Essential Resources. `PveStandaloneBuild.Build` validates the asset before building. TMP's bundled resources and shaders live in `Assets/TextMesh Pro` and must be retained when migrating the project. `PveBattleUi.HudText` controls HUD text rendering; the plain debug controls remain separate.

The bundled fonts are distributed unmodified under the SIL Open Font License 1.1. Their copyright notices and full licenses are included in `CinzelDecorative-OFL.txt`, `Barlow-OFL.txt` and `Spectral-OFL.txt`.

To change fonts later, add a licensed `.ttf` or `.otf` to this folder, then update the `Resources.Load<Font>` paths in `BossPreview/PveBattleUi.cs`. `NumberFont` is the numeric face and `HeadingFont` is the decorative face. They are Unity-owned Resources assets; do not destroy them when closing the UI. Rebuild the Windows player to update the web menu's launched battle window.
