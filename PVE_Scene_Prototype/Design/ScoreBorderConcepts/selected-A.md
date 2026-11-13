# Selected A: celestial arc

Created with the built-in image_gen tool, editing `A-celestial-arc.png`.

Final asset: `Assets/PVEEnvironment/Resources/BattleUI/ScoreCelestialArc.png`.
The asset contains only the transparent ornament. Unity renders the score and title separately.
The HUD uses a UV inset to omit the preview margins while retaining the complete source PNG.

## Final edit prompt

Use case: background-extraction / precise-object-edit. Edit the provided selected game HUD concept A into a production transparent ornament asset. KEEP the original double golden celestial arc and all four four-point star glints, their exact shape, positions, stroke weights, warm gold gradients and restrained soft glow. REMOVE all text completely ("ROUND SCORE" and "1280"), leaving that region empty and transparent. REMOVE the entire dark purple background, replacing it with true alpha transparency, including the empty interior of the arc and the exterior. Preserve the original image framing and ornament positions relative to the canvas. Do not redraw, change or add ornaments. Do not close the open top/right edges. No letters, numbers, symbols beyond the original star glints, watermark, checkerboard baked into pixels, or solid background. Final output is only the original golden half-enclosing arc with stars, clean alpha edges, for overlaying behind runtime text in Unity.
