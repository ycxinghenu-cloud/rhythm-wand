using UnityEngine;

// Presentation only: shared IMGUI styles for the Windows prototype.
public static class WandUi
{
    public static readonly Color Ink = new Color(.055f,.08f,.12f);
    public static readonly Color Accent = new Color(.39f,.89f,.83f);
    public static readonly Color Quiet = new Color(.60f,.68f,.77f);
    public static readonly Color Warm = new Color(1f,.73f,.40f);
    public static GUIStyle Title, Body, Small, Caption, Center, Score, Result, Button, Primary, Toggle, Card;
    static Font font;

    public static void Ensure()
    {
        if(Title!=null)return;
        // Use the Windows Chinese font at runtime, including standalone builds.
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},24);
        Title=Text(28,Color.white);Title.fontStyle=FontStyle.Bold;
        Body=Text(18,new Color(.88f,.93f,.98f));
        Small=Text(15,Quiet);
        Caption=Text(16,Accent);
        Center=new GUIStyle(Body){alignment=TextAnchor.MiddleCenter};
        Score=Text(32,Color.white);Score.alignment=TextAnchor.MiddleCenter;
        Result=Text(24,Accent);Result.alignment=TextAnchor.MiddleCenter;
        Button=new GUIStyle(GUI.skin.button){font=font,fontSize=18,wordWrap=true,
            padding=new RectOffset(12,12,8,8),margin=new RectOffset(0,0,4,4),border=new RectOffset(8,8,8,8)};
        Button.normal.background=Tile(new Color(.12f,.18f,.25f));Button.normal.textColor=Color.white;
        Button.hover.background=Tile(new Color(.18f,.27f,.34f));Button.hover.textColor=Color.white;
        Button.active.background=Tile(new Color(.08f,.13f,.19f));Button.active.textColor=Accent;
        Button.focused=Button.hover;
        Primary=new GUIStyle(Button);
        Primary.normal.background=Tile(Accent);Primary.normal.textColor=Ink;
        Primary.hover.background=Tile(new Color(.56f,.97f,.91f));Primary.hover.textColor=Ink;
        Primary.active.background=Tile(new Color(.28f,.72f,.68f));Primary.active.textColor=Ink;
        Primary.focused=Primary.hover;
        Toggle=new GUIStyle(GUI.skin.toggle){font=font,fontSize=17,wordWrap=true};
        Toggle.normal.textColor=Toggle.onNormal.textColor=new Color(.88f,.93f,.98f);
        Card=new GUIStyle {padding=new RectOffset(16,16,12,12),margin=new RectOffset(0,0,4,4),border=new RectOffset(8,8,8,8)};
        Card.normal.background=Tile(new Color(.09f,.14f,.20f));
    }
    static GUIStyle Text(int size,Color color)
    {
        var style=new GUIStyle(GUI.skin.label){font=font,fontSize=size,wordWrap=true,padding=new RectOffset(0,0,2,2)};
        style.normal.textColor=color;return style;
    }
    static Texture2D Tile(Color color)
    {
        const int size=24;const float radius=8;
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        for(int y=0;y<size;y++)for(int x=0;x<size;x++) {
            float dx=Mathf.Max(0,Mathf.Max(radius-x-.5f,x+.5f-(size-radius)));
            float dy=Mathf.Max(0,Mathf.Max(radius-y-.5f,y+.5f-(size-radius)));
            var pixel=color;pixel.a*=Mathf.Clamp01(radius-Mathf.Sqrt(dx*dx+dy*dy));
            texture.SetPixel(x,y,pixel);
        }
        texture.Apply();return texture;
    }
    public static void Fill(Rect rect,Color color)
    {
        var previous=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=previous;
    }
    public static void Progress(Rect rect,float value)
    {
        Fill(rect,new Color(.12f,.20f,.26f));
        Fill(new Rect(rect.x,rect.y,rect.width*Mathf.Clamp01(value),rect.height),Accent);
    }
}
