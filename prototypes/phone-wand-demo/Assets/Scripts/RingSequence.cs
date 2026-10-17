using UnityEngine;

// All durations use active game time, so pausing/disconnecting freezes the encounter.
public class RingSequence
{
    public enum Phase { Orbs, Clearing, Ring }
    public const float OrbRoundSeconds=14, ApproachSeconds=4, WindowSeconds=5;
    // Twice the previous speed (8.75 units / 3 seconds), with a longer approach.
    public const float NearDepth=.25f, ApproachSpeed=35f/6f;
    public const float FarDepth=NearDepth+ApproachSpeed*ApproachSeconds;
    public Phase Current { get; private set; }
    public float Elapsed { get; private set; }
    public bool CanSpawnOrbs => Current==Phase.Orbs;
    public float RingDepth => Mathf.Lerp(FarDepth,NearDepth,Mathf.Clamp01(Elapsed/ApproachSeconds));
    public void Reset(bool ringFirst=false)
    {
        Current=ringFirst?Phase.Clearing:Phase.Orbs; Elapsed=0;
    }
    public void RequestRing()
    {
        if (Current==Phase.Orbs) Enter(Phase.Clearing);
    }
    public void CompleteRing()
    {
        // Success continues immediately, even if the ring has not arrived yet.
        if (Current==Phase.Ring && Elapsed<WindowSeconds)Enter(Phase.Orbs);
    }
    public void Tick(float dt, int activeOrbs, bool automaticRings=true)
    {
        if (!float.IsFinite(dt) || dt<=0) return;
        Elapsed+=dt;
        switch(Current) {
            case Phase.Orbs:
                if(automaticRings && Elapsed>=OrbRoundSeconds)Enter(Phase.Clearing);
                break;
            case Phase.Clearing:
                if(activeOrbs==0)Enter(Phase.Ring);
                break;
            case Phase.Ring:
                if(Elapsed>=WindowSeconds)Enter(Phase.Orbs);
                break;
        }
    }
    void Enter(Phase phase) { Current=phase;Elapsed=0; }
}
