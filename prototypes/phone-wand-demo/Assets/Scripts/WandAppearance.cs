using System.Collections.Generic;
using UnityEngine;

// Visual geometry only. The receiver still owns the pivot, rotation and movement;
// SwordOrbGame still owns the original invisible 0.5..3.2 judgement segment.
[ExecuteAlways]
public class WandAppearance : MonoBehaviour
{
    public const float Length=3.29f; // Previous top marker: 3.23 + 0.12 / 2.
    readonly List<Mesh> meshes=new List<Mesh>();
    Material wood;

    public static void Apply(Transform pivot)
    {
        // Retain the old scene objects so saved references / pivot checks survive.
        foreach(string name in new[]{"Stick","Phone front","Top marker","Right marker","Handle","Guard"}) {
            var part=pivot.Find(name);if(part)part.gameObject.SetActive(false);
        }
        if(pivot.Find("Carved wooden wand"))return;
        var model=new GameObject("Carved wooden wand");
        model.transform.SetParent(pivot,false);
        model.AddComponent<WandAppearance>().Build();
    }

    void Build()
    {
        wood=new Material(Resources.Load<Shader>("WandWood")){name="Warm carved walnut"};
        var grip=new Color(.42f,.24f,.125f);
        var shaft=new Color(.56f,.34f,.18f);
        var ridge=new Color(.50f,.29f,.13f);
        var dark=new Color(.28f,.135f,.06f);

        // Rounded heel and hand-carved, slightly knotted grip; no sword guard.
        Surface("Carved grip",64,40,t=>new Vector3(.012f*Mathf.Sin(t*Mathf.PI),t*.78f,0),
            (t,a)=>GripRadius(t)*(1+.045f*Mathf.Sin(5*a+8*t)+.025f*Mathf.Cos(3*a-13*t)),
            t=>Color.Lerp(grip*.82f,grip,Mathf.Sin(Mathf.PI*t)),0,.78f);

        // The entire length, including the rounded tip, ends at the old tip height.
        Surface("Tapered wooden shaft",104,32,t=>new Vector3(.018f*Mathf.Sin(Mathf.PI*t),.74f+t*(Length-.74f),.008f*Mathf.Sin(2*Mathf.PI*t)),
            (t,a)=>Mathf.Lerp(.077f,.019f,Mathf.Pow(t,.8f))*(1+.027f*Mathf.Sin(a*5+t*22)),
            t=>Color.Lerp(shaft,shaft*.84f,t),.74f,Length);

        // A small wooden shoulder joins the grip to the shaft, followed by two
        // understated carved collars. These are wood, not a metal cross-guard.
        Surface("Grip shoulder",16,40,t=>new Vector3(0,.70f+t*.15f,0),
            (t,a)=>.079f+.024f*Mathf.Sin(Mathf.PI*t),t=>ridge,.70f,.85f);
        Collar("Lower carved bead",.695f,.025f,.102f,.014f,dark);
        Collar("Upper carved bead",.818f,.018f,.078f,.012f,ridge);

        // An uneven vine-like relief winds around the handle. It is actual mesh,
        // so it remains three-dimensional when the phone turns the wand.
        for(int strand=0;strand<2;strand++) {
            int index=strand;
            Curve("Carved root relief "+strand,180,8,t=>{
                float h=.09f+t*.56f,a=t*Mathf.PI*6+index*Mathf.PI+.18f*Mathf.Sin(t*15);
                float r=GripRadius(h/.78f)+.004f;
                return new Vector3(.012f*Mathf.Sin(h/.78f*Mathf.PI)+Mathf.Cos(a)*r,h,Mathf.Sin(a)*r);
            },t=>.007f*Mathf.Sin(Mathf.PI*t)+.0015f,index==0?ridge:grip*.88f);
        }
        // Fine raised grain follows the lower shaft and fades smoothly into it.
        for(int strand=0;strand<3;strand++) {
            int index=strand;
            Curve("Shaft carving "+strand,56,6,t=>{
                float y=.84f+t*.63f,u=(y-.74f)/(Length-.74f),a=index*Mathf.PI*2/3+.35f*Mathf.Sin(t*4);
                float r=Mathf.Lerp(.077f,.019f,Mathf.Pow(u,.8f));
                return new Vector3(.018f*Mathf.Sin(Mathf.PI*u)+Mathf.Cos(a)*r,y,.008f*Mathf.Sin(2*Mathf.PI*u)+Mathf.Sin(a)*r);
            },t=>.0035f*Mathf.Sin(Mathf.PI*t)+.0005f,ridge);
        }
    }

    static float GripRadius(float t)
    {
        // Both ends remain inside the old visual extent [0, 3.29].
        if(t<.055f)return Mathf.Lerp(.07f,.135f,Mathf.Sin(t/.055f*Mathf.PI*.5f));
        return .088f+.047f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*t)),.7f)
            +.008f*Mathf.Sin(t*22)*Mathf.Sin(Mathf.PI*t);
    }

    void Collar(string name,float y,float height,float radius,float bulge,Color color)
    {
        Surface(name,10,40,t=>Vector3.up*(y+t*height),
            (t,a)=>radius+bulge*Mathf.Sin(Mathf.PI*t),t=>color,y,y+height);
    }

    void Surface(string name,int rows,int sides,System.Func<float,Vector3> center,
        System.Func<float,float,float> radius,System.Func<float,Color> color,float start,float end)
    {
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();
        var triangles=new List<int>();
        for(int i=0;i<=rows;i++) {
            float t=i/(float)rows;
            for(int j=0;j<=sides;j++) {
                float u=j/(float)sides,a=u*Mathf.PI*2;
                vertices.Add(center(t)+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius(t,a));
                uv.Add(new Vector2(u,Mathf.Lerp(start,end,t)));colors.Add(color(t));
            }
        }
        Stitch(triangles,rows,sides);
        Cap(vertices,uv,colors,triangles,0,sides,center(0),color(0),false);
        Cap(vertices,uv,colors,triangles,rows*(sides+1),sides,center(1),color(1),true);
        AddMesh(name,vertices,uv,colors,triangles);
    }

    void Curve(string name,int rows,int sides,System.Func<float,Vector3> point,System.Func<float,float> radius,Color color)
    {
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();
        var triangles=new List<int>();
        for(int i=0;i<=rows;i++) {
            float t=i/(float)rows;
            var p=point(t);var tangent=(point(Mathf.Min(1,t+.001f))-point(Mathf.Max(0,t-.001f))).normalized;
            var normal=Vector3.Cross(tangent,Vector3.forward).normalized;
            var across=Vector3.Cross(normal,tangent).normalized;
            for(int j=0;j<=sides;j++) {
                float u=j/(float)sides,a=u*2*Mathf.PI;
                vertices.Add(p+(normal*Mathf.Cos(a)+across*Mathf.Sin(a))*radius(t));
                uv.Add(new Vector2(u,p.y));colors.Add(color);
            }
        }
        Stitch(triangles,rows,sides);
        AddMesh(name,vertices,uv,colors,triangles);
    }

    static void Stitch(List<int> triangles,int rows,int sides)
    {
        for(int i=0;i<rows;i++)for(int j=0;j<sides;j++) {
            int a=i*(sides+1)+j,b=a+sides+1;
            triangles.Add(a);triangles.Add(b);triangles.Add(a+1);
            triangles.Add(a+1);triangles.Add(b);triangles.Add(b+1);
        }
    }

    static void Cap(List<Vector3> vertices,List<Vector2> uv,List<Color> colors,List<int> triangles,
        int edge,int sides,Vector3 center,Color color,bool top)
    {
        int index=vertices.Count;vertices.Add(center);uv.Add(new Vector2(.5f,center.y));colors.Add(color);
        for(int j=0;j<sides;j++) {
            triangles.Add(index);triangles.Add(edge+j+(top?1:0));triangles.Add(edge+j+(top?0:1));
        }
    }

    void AddMesh(string name,List<Vector3> vertices,List<Vector2> uv,List<Color> colors,List<int> triangles)
    {
        var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetColors(colors);
        mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var part=new GameObject(name);part.transform.SetParent(transform,false);
        part.AddComponent<MeshFilter>().sharedMesh=mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial=wood;
    }

    void OnDestroy()
    {
        foreach(var mesh in meshes)Release(mesh);
        if(wood)Release(wood);
    }
    static void Release(Object value)
    {
        if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);
    }
}
