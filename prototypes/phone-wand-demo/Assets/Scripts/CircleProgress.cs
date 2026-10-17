using UnityEngine;

// Observe the normal wand rotation; this class never controls the wand pose.
public class CircleProgress
{
    public const float RequiredDegrees = 180f;
    public float Degrees { get; private set; }
    public bool Completed { get; private set; }
    readonly System.Collections.Generic.List<Vector2> covered = new System.Collections.Generic.List<Vector2>();
    bool anchored;
    float previous;
    public void Reset() { Degrees = 0; Completed = false; anchored = false; covered.Clear(); }
    public void BreakStroke() { anchored = false; }
    public bool SampleRotation(Quaternion wandRotation, Quaternion viewRotation)
    {
        var direction=Quaternion.Inverse(viewRotation)*(wandRotation*Vector3.up);
        var planar=new Vector2(direction.x,direction.y);
        // A blade pointing almost into/out of the screen has no reliable screen
        // heading. Break the stroke so passing through this pole cannot add an arc.
        bool visible=float.IsFinite(planar.x) && float.IsFinite(planar.y) && planar.sqrMagnitude>=.0625f;
        return Sample(visible ? Mathf.Atan2(planar.y,planar.x)*Mathf.Rad2Deg : 0,visible);
    }
    public bool Sample(float angle, bool active)
    {
        if (Completed) return false;
        if (!active) { BreakStroke(); return false; }
        if (!anchored) { previous = angle; anchored = true; return false; }
        float delta = Mathf.DeltaAngle(previous, angle);
        float start = Mathf.Repeat(delta < 0 ? previous + delta : previous, 360);
        previous = angle;
        // Ignore a discontinuity without erasing legitimate progress already made.
        if (!float.IsFinite(delta) || Mathf.Abs(delta) > 100) return false;
        float end = start + Mathf.Abs(delta);
        if (end > 360) { AddArc(start,360); AddArc(0,end-360); }
        else AddArc(start,end);
        if (Degrees + .01f < RequiredDegrees) return false;
        Completed = true; return true;
    }
    void AddArc(float start, float end)
    {
        if (end <= start) return;
        // Union of actually observed arcs: hesitation never removes progress,
        // but shaking across the same short arc cannot repeatedly earn credit.
        for (int i=covered.Count-1;i>=0;i--) {
            var arc=covered[i];
            if (end < arc.x || start > arc.y) continue;
            start=Mathf.Min(start,arc.x); end=Mathf.Max(end,arc.y); covered.RemoveAt(i);
        }
        covered.Add(new Vector2(start,end));
        Degrees=0; foreach(var arc in covered) Degrees+=arc.y-arc.x;
    }
}
