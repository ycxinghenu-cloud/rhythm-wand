using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    public abstract class SpellVfxInstance : MonoBehaviour
    {
        private SpellVfxDirector owner;
        private bool completed;

        protected SpellVfxRequest Request { get; private set; }
        protected SpellVfxDefinition Definition { get; private set; }
        protected SpellVfxHandle Handle { get; private set; }
        protected float Elapsed { get; private set; }
        protected float RuntimeIntensity { get; private set; }
        protected bool StopRequested { get; private set; }
        protected float StopElapsed { get; private set; }
        internal SpellVfxRequest InternalRequest => Request;
        internal SpellVfxHandle InternalHandle => Handle;

        internal void InternalPlay(
            SpellVfxDirector director,
            SpellVfxHandle handle,
            SpellVfxRequest request,
            SpellVfxDefinition definition)
        {
            owner = director;
            Handle = handle;
            Request = request;
            Definition = definition;
            Elapsed = 0f;
            RuntimeIntensity = request.intensity * definition.defaultIntensity;
            StopRequested = false;
            StopElapsed = 0f;
            completed = false;
            OnPlay();
        }

        private void Update()
        {
            if (completed) return;
            var deltaTime = Time.deltaTime * Request.playbackSpeed * Definition.defaultPlaybackSpeed;
            Elapsed += deltaTime;
            if (StopRequested) StopElapsed += deltaTime;
            OnTick(deltaTime);
        }

        internal void InternalStop(VfxStopMode mode)
        {
            if (completed) return;
            if (mode == VfxStopMode.Immediate)
            {
                Complete();
                return;
            }

            StopRequested = true;
            OnFadeOutRequested();
        }

        internal void InternalSetIntensity(float intensity)
        {
            RuntimeIntensity = Mathf.Max(0.01f, intensity) * Definition.defaultIntensity;
            OnIntensityChanged();
        }

        internal void InternalRetarget(Transform target)
        {
            var request = Request;
            request.targetAnchor = target;
            Request = request;
            OnRetargeted();
        }

        internal void InternalReturnedToPool()
        {
            OnReturnedToPool();
        }

        protected Vector3 SourcePosition => Request.sourceAnchor != null
            ? Request.sourceAnchor.position
            : transform.position;

        protected Vector3 TargetPosition => Request.targetAnchor != null
            ? Request.targetAnchor.position
            : Request.targetPosition;

        protected Color EffectColor => Request.overrideColor ? Request.color : Definition.defaultColor;
        protected float SizeScale => Request.sizeScale * Definition.defaultSize;
        protected float DurationScale => Request.durationScale * Definition.defaultDuration;

        protected void SignalImpact(Vector3 position)
        {
            owner?.InternalImpact(this, position);
        }

        protected void Complete()
        {
            if (completed) return;
            completed = true;
            owner?.InternalComplete(this);
        }

        protected abstract void OnPlay();
        protected abstract void OnTick(float deltaTime);
        protected virtual void OnFadeOutRequested() { }
        protected virtual void OnIntensityChanged() { }
        protected virtual void OnRetargeted() { }
        protected virtual void OnReturnedToPool() { }
    }
}
