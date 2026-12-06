using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>One visible incoming spell per Defense note. Driven entirely by the music clock.</summary>
    public sealed class BossAttackGraphic : MaskableGraphic
    {
        public readonly struct Bolt
        {
            public readonly Vector2 Origin, Target;
            public readonly float Travel, Feedback;
            public readonly NoteGrade Grade;
            public Bolt(Vector2 origin,Vector2 target,float travel,NoteGrade grade,float feedback)
            {Origin=origin;Target=target;Travel=travel;Grade=grade;Feedback=feedback;}
        }
        private readonly List<Bolt> bolts=new List<Bolt>();
        public void Present(List<Bolt> visible)
        {
            bolts.Clear();bolts.AddRange(visible);raycastTarget=false;SetVerticesDirty();
        }
        private Vector2 Pixel(Vector2 uv)=>Vector2.Scale(uv-Vector2.one*.5f,rectTransform.rect.size);
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float unit=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height);
            foreach(var bolt in bolts)
            {
                Vector2 a=Pixel(bolt.Origin),b=Pixel(bolt.Target);
                if(bolt.Grade!=NoteGrade.Pending)
                {
                    float t=Mathf.Clamp01(bolt.Feedback),alpha=1-t;
                    bool miss=bolt.Grade==NoteGrade.Miss;
                    var color=miss?new Color(1,.18f,.25f,alpha):new Color(.3f,1,1,alpha);
                    Ring(mesh,b,unit*(.012f+t*.055f),unit*.003f,color);
                    if(!miss)
                    {
                        // Break the incoming spell into sparks instead of sending an attack to Boss.
                        for(int i=0;i<7;i++)
                        {
                            float angle=(i*360f/7+20)*Mathf.Deg2Rad;
                            Vector2 dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                            Vector2 p=b+dir*unit*(.02f+t*.075f);
                            Line(mesh,p,p+dir*unit*.013f*(1-t),unit*.002f,color);
                        }
                    }
                    continue;
                }
                float progress=Mathf.Clamp01(bolt.Travel);
                // Boss charges first, then the bolt travels from its visible sprite to this target.
                float charging=Mathf.Clamp01(progress/.22f);
                var purple=new Color(.82f,.32f,1,.8f);
                if(progress<.22f)
                {
                    Ring(mesh,a,unit*(.006f+charging*.02f),unit*.002f,purple);
                    Disc(mesh,a,unit*(.003f+charging*.004f),new Color(1,.8f,1,.9f));
                }
                else
                {
                    float flight=(progress-.22f)/.78f;
                    Vector2 head=Vector2.Lerp(a,b,flight);
                    Vector2 tail=Vector2.Lerp(a,b,Mathf.Max(0,flight-.16f));
                    Line(mesh,tail,head,unit*.009f,new Color(.75f,.15f,1,.13f));
                    Line(mesh,tail,head,unit*.0025f,purple);
                    Disc(mesh,head,unit*.01f,new Color(.75f,.2f,1,.23f));
                    Disc(mesh,head,unit*.004f,new Color(1,.85f,1,.95f));
                }
            }
        }
        private static void Ring(VertexHelper m,Vector2 p,float r,float w,Color c)
        {
            for(int i=0;i<40;i++)
            {
                float a=i*Mathf.PI*2/40,b=(i+1)*Mathf.PI*2/40;
                Line(m,p+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r,
                    p+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*r,w,c);
            }
        }
        private static void Disc(VertexHelper m,Vector2 p,float r,Color c)
        {
            for(int i=0;i<20;i++)
            {
                float a=i*Mathf.PI*2/20,b=(i+1)*Mathf.PI*2/20;
                int v=m.currentVertCount;
                m.AddVert(p,c,Vector2.zero);
                m.AddVert(p+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r,c,Vector2.zero);
                m.AddVert(p+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*r,c,Vector2.zero);
                m.AddTriangle(v,v+1,v+2);
            }
        }
        private static void Line(VertexHelper m,Vector2 a,Vector2 b,float width,Color color)
        {
            Vector2 dir=(b-a).normalized,n=new Vector2(-dir.y,dir.x)*width*.5f;
            int v=m.currentVertCount;
            m.AddVert(a-n,color,Vector2.zero);m.AddVert(a+n,color,Vector2.zero);
            m.AddVert(b+n,color,Vector2.zero);m.AddVert(b-n,color,Vector2.zero);
            m.AddTriangle(v,v+1,v+2);m.AddTriangle(v,v+2,v+3);
        }
    }
}
