using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Crisp procedural rings. Visual decoration never changes the hit region.</summary>
    public sealed class MagicNoteGraphic : MaskableGraphic
    {
        private float radius, progress, feedback, lateProgress, opacity = 1, approachOpacity = 1;
        private NoteStyle style;
        private NoteGrade grade = NoteGrade.Pending;
        private NoteKind kind;
        private NoteAction action;
        public void Present(float pixelRadius, float approachProgress, NoteStyle theme, NoteKind type,
            NoteGrade result = NoteGrade.Pending, float feedbackProgress = 0, float alpha = 1,
            float approachAlpha = 1, float lateWindowProgress = 0, NoteAction purpose = NoteAction.PhaseDefault)
        {
            radius = pixelRadius; progress = approachProgress; style = theme; kind = type;
            grade = result; feedback = Mathf.Clamp01(feedbackProgress); opacity = alpha;
            action = purpose;
            approachOpacity = Mathf.Clamp01(approachAlpha);
            lateProgress = Mathf.Clamp01(lateWindowProgress);
            raycastTarget = false; SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (style == null || radius <= 0) return;
            var gold = kind == NoteKind.Cast ? style.castColor : action == NoteAction.Defense ?
                new Color(.79f,.38f,1) : action == NoteAction.Attack ? new Color(1,.43f,.12f) : style.targetColor;
            float width = style.lineWidth;
            if (grade != NoteGrade.Pending)
            {
                var c = grade == NoteGrade.Miss ? style.missColor : style.hitColor;
                float fade = (1 - feedback) * opacity;
                if (grade == NoteGrade.Miss)
                {
                    Ring(mesh,radius * (1 + feedback * .18f), width, Tint(c, fade * .5f));
                    Line(mesh,new Vector2(-radius*.18f,-radius*.18f),new Vector2(radius*.18f,radius*.18f),width,Tint(c,fade));
                    Line(mesh,new Vector2(-radius*.18f,radius*.18f),new Vector2(radius*.18f,-radius*.18f),width,Tint(c,fade));
                }
                else
                {
                    GlowRing(mesh, radius * (1 + feedback * .75f), width, Tint(c,fade));
                    Ring(mesh,radius * (1 + feedback * .3f),width*.5f,Tint(gold,fade*.65f));
                    for (int i=0;i<16;i++)
                    {
                        float a = i * Mathf.PI * 2 / 16;
                        Vector2 dir = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                        float reach = radius * (1.1f + feedback * (i%2==0 ? 1.2f : .65f));
                        Line(mesh,dir*reach,dir*(reach+radius*.12f*(1-feedback)),width*.65f,Tint(c,fade));
                        Diamond(mesh,dir*(reach+radius*.15f),width*(1-feedback)*1.3f,Tint(gold,fade));
                    }
                }
                return;
            }
            // Dark translucent center keeps the target readable over the wand and effects.
            // After the beat, unwind and fade the target immediately instead of holding
            // a bright, motionless circle for the entire late hit window. Its hit radius stays fixed.
            float remaining = 1-lateProgress;
            Disc(mesh,radius,Tint(new Color(.055f,.025f,.10f,1),opacity*remaining*.48f));
            GlowRing(mesh,radius,width,Tint(gold,opacity*remaining*.95f),remaining);
            Ring(mesh,radius*.88f,.65f,Tint(gold,opacity*remaining*.32f),remaining);
            if (approachOpacity > 0)
            {
                // Preserve the approach velocity across the beat, then smoothly fade only this ring.
                float outer = radius * Mathf.Max(.05f,Mathf.LerpUnclamped(style.approachScale,1,progress));
                GlowRing(mesh,outer,width*.9f,Tint(style.approachColor,opacity*approachOpacity*.85f));
                // The glint continues rotating during the fade; it does not snap back or stop on the beat.
                float angle = Mathf.LerpUnclamped(90,-270,progress)*Mathf.Deg2Rad;
                Diamond(mesh,new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*outer,width*2.2f,Tint(Color.white,opacity*approachOpacity*.9f));
            }
            if (style.showRunes)
            {
                for (int i=0;i<8;i++)
                {
                    float a = (i*45+22.5f)*Mathf.Deg2Rad;
                    Vector2 d = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    Diamond(mesh,d*radius*1.13f,radius*.035f,Tint(gold,opacity*approachOpacity*.55f));
                    Line(mesh,d*radius*1.2f,d*radius*1.28f,.75f,Tint(gold,opacity*approachOpacity*.3f));
                }
            }
            if (kind == NoteKind.Cast)
            {
                for (int i=0;i<4;i++)
                {
                    float a=(45+i*90)*Mathf.Deg2Rad, b=(135+i*90)*Mathf.Deg2Rad;
                    Line(mesh,new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius*.66f,
                        new Vector2(Mathf.Cos(b),Mathf.Sin(b))*radius*.66f,1,Tint(gold,opacity*remaining*.7f));
                }
            }
        }
        private static Color Tint(Color c,float a) => new Color(c.r,c.g,c.b,c.a*a);
        private static void GlowRing(VertexHelper m,float r,float w,Color c,float coverage=1)
        {
            Ring(m,r,w*5,Tint(c,.04f),coverage); Ring(m,r,w*2.5f,Tint(c,.12f),coverage); Ring(m,r,w,c,coverage);
        }
        private static void Ring(VertexHelper m,float r,float w,Color c,float coverage=1)
        {
            const int count=128;
            float inner=Mathf.Max(0,r-w*.5f),outer=r+w*.5f;
            for(int i=0;i<count;i++)
            {
                if(i/(float)count>=coverage) break;
                float a=i*Mathf.PI*2/count,b=Mathf.Min((i+1)/(float)count,coverage)*Mathf.PI*2;
                Vector2 va=new Vector2(Mathf.Cos(a),Mathf.Sin(a)),vb=new Vector2(Mathf.Cos(b),Mathf.Sin(b));
                Quad(m,va*inner,va*outer,vb*outer,vb*inner,c);
            }
        }
        private static void Disc(VertexHelper m,float r,Color c)
        {
            int first=m.currentVertCount;
            m.AddVert(Vector3.zero,c,Vector2.zero);
            for(int i=0;i<=64;i++) {float a=i*Mathf.PI*2/64;m.AddVert(new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0),c,Vector2.zero);}
            for(int i=0;i<64;i++) m.AddTriangle(first,first+i+1,first+i+2);
        }
        private static void Diamond(VertexHelper m,Vector2 p,float r,Color c) =>
            Quad(m,p+Vector2.up*r,p+Vector2.right*r,p+Vector2.down*r,p+Vector2.left*r,c);
        private static void Line(VertexHelper m,Vector2 a,Vector2 b,float width,Color c)
        {
            var d=(b-a).normalized; var n=new Vector2(-d.y,d.x)*width*.5f;
            Quad(m,a-n,a+n,b+n,b-n,c);
        }
        private static void Quad(VertexHelper m,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            int v=m.currentVertCount;
            m.AddVert(a,color,Vector2.zero);m.AddVert(b,color,Vector2.zero);m.AddVert(c,color,Vector2.zero);m.AddVert(d,color,Vector2.zero);
            m.AddTriangle(v,v+1,v+2);m.AddTriangle(v,v+2,v+3);
        }
    }
}
