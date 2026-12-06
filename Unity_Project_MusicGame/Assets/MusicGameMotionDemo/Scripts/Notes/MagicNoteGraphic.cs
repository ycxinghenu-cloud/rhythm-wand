using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>All distances are display distances. The timeline owns contact and timing.</summary>
    public sealed class MagicNoteGraphic : MaskableGraphic
    {
        private const int Sectors = 80;
        private static readonly Vector2[] Circle = MakeCircle();
        // AI辅助：协助调整外圈起始距离，沿用歌曲进度控制合拢时刻。
        public static float ApproachRadius(float targetRadius, float scale, float progress) =>
            targetRadius * Mathf.Max(.05f, Mathf.LerpUnclamped(scale, 1, progress));
        public static float GraphicDiameter(float targetRadius, float scale) =>
            2 * targetRadius * Mathf.Max(3, scale) + 30;
        private float radius, progress, feedback, opacity, approachOpacity, lateProgress;
        private NoteStyle style;
        private NoteGrade grade;
        private NoteKind kind;
        private NoteVisualTheme? palette;
        private bool cursor;

        public void Present(float pixelRadius, float approachProgress, NoteStyle theme, NoteKind type,
            NoteGrade result = NoteGrade.Pending, float feedbackProgress = 0, float alpha = 1,
            float approachAlpha = 1, float lateWindowProgress = 0, NoteVisualTheme? colors = null)
        {
            cursor = false;
            radius = pixelRadius; progress = approachProgress; style = theme; kind = type; grade = result;
            feedback = Mathf.Clamp01(feedbackProgress); opacity = alpha; palette = colors;
            approachOpacity = Mathf.Clamp01(approachAlpha); lateProgress = Mathf.Clamp01(lateWindowProgress);
            raycastTarget = false;
            SetVerticesDirty();
        }

        public void PresentCursor(float pixelRadius, NoteStyle theme)
        {
            Present(pixelRadius, 1, theme, NoteKind.Normal);
            cursor = true;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (style == null || radius <= 0) return;
            if (cursor) { DrawCursor(mesh); return; }

            bool isCast = kind == NoteKind.Cast;
            Color target = isCast ? palette?.Cast ?? style.castColor : palette?.Target ?? style.targetColor;
            Color approach = isCast ? target : palette?.Approach ?? style.approachColor;
            float stroke = Mathf.Clamp(radius * .092f, 1.3f, 3.5f) * style.lineWidth;
            float pixel = canvas != null ? 1f / Mathf.Max(.01f, canvas.scaleFactor) : 1f;
            if (grade != NoteGrade.Pending)
            {
                DrawFeedback(mesh, target, stroke, pixel);
                return;
            }

            float remaining = 1 - lateProgress;
            float alpha = opacity * remaining;
            if (alpha <= 0) return;
            Color? sceneLight = palette?.Light;
            Color? light = isCast ? (Color?)target : sceneLight;
            float coreScale = sceneLight.HasValue ? 1.08f : .88f;
            float outline = Mathf.Max(pixel, stroke * .48f);
            if (isCast)
            {
                // Only the diamond has a backing. The four spaces between it and the rim stay open.
                DrawCastSeal(mesh, target, stroke, pixel, alpha);
                float inside = radius - (stroke * coreScale + outline) * .5f;
                SmoothStroke(mesh, inside, outline, Tint(CastInk, .96f * alpha), pixel, remaining);
            }
            else
            {
                Color? face = palette?.Face;
                Color center = face.HasValue ? Tint(face.Value, .96f * alpha) : Tint(target, .16f * alpha);
                Color rim = face.HasValue ? Tint(face.Value, .94f * alpha) : Tint(Ink, .56f * alpha);
                float faceRadius = face.HasValue ? radius - stroke * .45f : radius * .75f;
                Band(mesh, 0, faceRadius, center, rim);
                Band(mesh, faceRadius, radius + stroke * 2, rim, Tint(rim, 0));
            }
            LightRing(mesh, radius, stroke, target, alpha, pixel, coreScale, remaining, haloWidth: 1.70f,
                haloOpacity: sceneLight.HasValue ? .88f : .68f, light: light);
            if (!isCast)
            {
                Color innerLine = light.HasValue ? Color.Lerp(target, light.Value, .60f) : target;
                SmoothStroke(mesh, radius * .79f, stroke * .50f, Tint(innerLine, alpha * .92f), pixel, remaining);
            }

            // A hollow, concave four-point star. The cut-out centre survives at small split-screen sizes.
            Star(mesh, Vector2.zero, radius * .43f, target, alpha);
            if (approachOpacity <= 0) return;

            // The luminous core lands exactly on the fixed target ring at progress == 1.
            float outer = ApproachRadius(radius, style.approachScale, progress);
            float movingAlpha = opacity * approachOpacity;
            // Keep a solid coloured approach circle legible against both candlelight and shadows.
            float outerStroke = Mathf.Max(2.1f * pixel, stroke * 1.05f);
            float keyline = Mathf.Max(pixel, outerStroke * .32f);
            Color outerHue = isCast ? Color.Lerp(target, new Color(1f, .18f, .67f), .48f) : approach;
            SmoothStroke(mesh, outer, outerStroke + 2f * keyline, Tint(Ink, .93f * movingAlpha), pixel);
            SmoothStroke(mesh, outer, outerStroke, Tint(outerHue, movingAlpha), pixel);
            SmoothStroke(mesh, outer, outerStroke * .32f, Tint(Color.Lerp(outerHue, Color.white, .48f), movingAlpha), pixel);
            if (!style.showRunes) return;
            float angle = Mathf.LerpUnclamped(0, Mathf.PI * .5f, progress);
            for (int i = 0; i < 4; i++)
            {
                float bearing = angle + i * Mathf.PI * .5f;
                // The faint arcs travel with the shrinking rim.
                SmoothStroke(mesh, outer + stroke * 1.26f, stroke * .32f,
                    Tint(approach, movingAlpha * .35f), pixel, .12f, bearing + .12f);
            }
        }

        private static readonly Color Ink = new Color(.018f, .022f, .080f);
        private static readonly Color CastInk = new Color(.15f, .025f, .12f);

        // AI辅助：协助根据实机截图调整按键圈的镂空图案与描边，使它在相同场景中区别于普通圈。
        private void DrawCastSeal(VertexHelper mesh, Color pink, float stroke, float pixel, float alpha)
        {
            float r = radius * .71f;
            // On a diamond the radius on either axis grows by sqrt(2) per unit of stroke width.
            float halfWidth = Mathf.Min(r * .24f, Mathf.Max(pixel * .65f, stroke * .43f) * 1.4142f);
            float feather = Mathf.Min(halfWidth, pixel * .70f);
            float inner = r - halfWidth - feather;
            Color face = Tint(CastInk, .83f * alpha);
            Color edge = Tint(Color.Lerp(pink, Color.white, .18f), alpha);
            Quad(mesh, Vector2.right * inner, Vector2.down * inner,
                Vector2.left * inner, Vector2.up * inner, face);
            int first = mesh.currentVertCount;
            for (int i = 0; i <= 4; i++)
            {
                Vector2 d = Circle[i * (Sectors / 4)];
                mesh.AddVert(d * inner, face, Vector2.zero);
                mesh.AddVert(d * (r - halfWidth + feather), edge, Vector2.zero);
                mesh.AddVert(d * (r + halfWidth - feather), edge, Vector2.zero);
                mesh.AddVert(d * (r + halfWidth + feather), Tint(pink, 0), Vector2.zero);
                if (i > 0) JoinStrips(mesh, first + (i - 1) * 4, 4);
            }
        }

        private void DrawFeedback(VertexHelper mesh, Color target, float stroke, float pixel)
        {
            float fade = opacity * (1 - feedback);
            if (fade <= 0) return;
            if (grade == NoteGrade.Miss)
            {
                Color miss = Tint(style.missColor, fade);
                SmoothStroke(mesh, radius * (1 + feedback * .18f), stroke * .7f, Tint(miss, .65f), pixel);
                Vector2 v = Vector2.one * radius * .20f;
                Line(mesh, -v, v, stroke * .72f, miss);
                v.y = -v.y;
                Line(mesh, -v, v, stroke * .72f, miss);
                return;
            }
            float spread = 1 - (1 - feedback) * (1 - feedback);
            Color? light = kind == NoteKind.Normal ? palette?.Light : null;
            LightRing(mesh, radius * (1 + spread * .75f), stroke, target, fade, pixel,
                light.HasValue ? 1.08f : .88f, light: light);
            SmoothStroke(mesh, radius * (1 + spread * .3f), stroke * .55f, Tint(Color.white, fade * .7f), pixel);
            for (int i = 0; i < 8; i++)
            {
                Vector2 d = Circle[i * 10];
                Spark(mesh, d * radius * (1 + spread * (i % 2 == 0 ? 1.15f : .70f)), d,
                    radius * (i % 2 == 0 ? .18f : .10f) * (1 - feedback), Tint(target, fade));
            }
        }

        private static void Star(VertexHelper mesh, Vector2 pos, float r, Color color, float alpha)
        {
            // cos³/sin³ trace the inward curved sides between the four long tips.
            int first = mesh.currentVertCount;
            for (int i = 0; i <= Sectors; i++)
            {
                var d = Circle[i];
                Vector2 point = new Vector2(d.x*d.x*d.x, d.y*d.y*d.y) * r;
                mesh.AddVert(pos + point * 1.32f, Tint(color, 0), Vector2.zero);
                mesh.AddVert(pos + point, Tint(color, alpha), Vector2.zero);
                mesh.AddVert(pos + point * .82f, Tint(Color.white, alpha), Vector2.zero);
                mesh.AddVert(pos + point * .53f, Tint(Color.white, alpha * .95f), Vector2.zero);
                if (i > 0) JoinStrips(mesh, first + (i-1)*4, 4);
            }
            Spark(mesh, pos, Vector2.up, r * .22f, Tint(color, alpha));
        }

        private static void Spark(VertexHelper mesh, Vector2 p, Vector2 axis, float r, Color c)
        {
            Vector2 side = new Vector2(-axis.y, axis.x) * r * .39f;
            Quad(mesh, p + axis*r, p + side, p - axis*r, p - side, c);
        }

        private static void LightRing(VertexHelper mesh, float r, float width, Color hue, float alpha, float pixel,
            float coreScale, float coverage = 1, float haloWidth = 2.8f, float haloOpacity = .95f, Color? light = null)
        {
            Color edge = Tint(hue, alpha * haloOpacity), clear = Tint(hue, 0);
            float shoulder = width * .5f;
            Band(mesh, r - width * haloWidth, r - shoulder, clear, edge, coverage);
            Band(mesh, r - shoulder, r + shoulder, edge, edge, coverage);
            Band(mesh, r + shoulder, r + width * haloWidth, edge, clear, coverage);
            Color core = light ?? Color.Lerp(hue, Color.white, .92f);
            SmoothStroke(mesh, r, width * coreScale, Tint(core, alpha), pixel, coverage);
        }

        // Pixel coverage of a stroke gives moving and subpixel rings a continuous edge on an overlay canvas.
        private static void SmoothStroke(VertexHelper mesh, float r, float width, Color color, float pixel,
            float coverage = 1, float rotation = 0)
        {
            float edge = (width + pixel) * .5f;
            float flat = Mathf.Abs(width - pixel) * .5f;
            Color peak = Tint(color, Mathf.Min(1, width / pixel));
            Color clear = Tint(color, 0);
            Band(mesh, r - edge, r - flat, clear, peak, coverage, rotation);
            if (flat > .001f) Band(mesh, r - flat, r + flat, peak, peak, coverage, rotation);
            Band(mesh, r + flat, r + edge, peak, clear, coverage, rotation);
        }

        private static void Hairline(VertexHelper mesh,float r,float width,Color hue,float alpha,float coverage)
        {
            Band(mesh,r-width*.5f,r+width*.5f,Tint(hue,alpha),Tint(hue,alpha),coverage);
        }

        private static readonly Color CursorBacking = new Color(.055f,.025f,.10f,.48f);
        private void DrawCursor(VertexHelper mesh)
        {
            Band(mesh,0,radius,CursorBacking,CursorBacking);
            CursorRing(mesh,radius,style.lineWidth,Tint(style.targetColor,.95f));
            Hairline(mesh,radius*.88f,.65f,style.targetColor,.32f,1);
            CursorRing(mesh,radius,style.lineWidth*.9f,Tint(style.approachColor,.85f));
            Quad(mesh,Vector2.up*(radius+style.lineWidth*2.2f), new Vector2(style.lineWidth*2.2f,radius),
                Vector2.up*(radius-style.lineWidth*2.2f),new Vector2(-style.lineWidth*2.2f,radius),Tint(Color.white,.9f));
        }

        private static void CursorRing(VertexHelper m,float r,float width,Color c)
        {
            Hairline(m,r,width*5,c,.04f,1); Hairline(m,r,width*2.5f,c,.12f,1); Hairline(m,r,width,c,1,1);
        }

        private static Color Tint(Color c,float alpha) => new Color(c.r,c.g,c.b,c.a*alpha);
        private static Vector2[] MakeCircle()
        {
            var points = new Vector2[Sectors+1];
            for (int i=0; i<Sectors; i++)
            {
                float a = i * (Mathf.PI*2/Sectors);
                points[i] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            points[Sectors] = points[0];
            return points;
        }

        private static void Band(VertexHelper mesh, float inner, float outer, Color inside, Color outside,
            float coverage = 1, float rotation = 0)
        {
            float end = Mathf.Clamp01(coverage) * Sectors;
            int pairs = Mathf.CeilToInt(end);
            int first = mesh.currentVertCount;
            float sin = Mathf.Sin(rotation), cos = Mathf.Cos(rotation);
            for (int i=0; i<=pairs; i++)
            {
                Vector2 d = Circle[i];
                if (i>end) d=Vector2.Lerp(Circle[i-1],d,end-(i-1));
                if (rotation!=0) d = new Vector2(d.x*cos-d.y*sin,d.x*sin+d.y*cos);
                mesh.AddVert(d * Mathf.Max(0,inner),inside,Vector2.zero);
                mesh.AddVert(d * outer,outside,Vector2.zero);
                if (i>0) JoinStrips(mesh,first+(i-1)*2,2);
            }
        }

        private static void JoinStrips(VertexHelper mesh, int start, int stride)
        {
            for (int j=0; j<stride-1; j++)
            {
                int a=start+j, b=a+stride;
                mesh.AddTriangle(a,a+1,b+1);
                mesh.AddTriangle(a,b+1,b);
            }
        }
        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float w, Color c)
        {
            Vector2 d = (b-a).normalized;
            Vector2 n = new Vector2(-d.y,d.x) * (w*.5f);
            Quad(mesh,a-n,a+n,b+n,b-n,c);
        }

        private static void Quad(VertexHelper mesh,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            int v=mesh.currentVertCount;
            mesh.AddVert(a,color,Vector2.zero);mesh.AddVert(b,color,Vector2.zero);
            mesh.AddVert(c,color,Vector2.zero);mesh.AddVert(d,color,Vector2.zero);
            mesh.AddTriangle(v,v+1,v+2);mesh.AddTriangle(v,v+2,v+3);
        }
    }
}
