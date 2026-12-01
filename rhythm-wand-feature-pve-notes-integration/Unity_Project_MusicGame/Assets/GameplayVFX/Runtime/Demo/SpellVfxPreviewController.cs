using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    public sealed class SpellVfxPreviewController : MonoBehaviour
    {
        [SerializeField] private SpellVfxDirector director;
        [SerializeField] private Transform sourceAnchor;
        [SerializeField] private Transform targetAnchor;
        [SerializeField] private Camera previewCamera;
        [SerializeField] private Canvas previewCanvas;
        [SerializeField] private bool showRuntimeControls = true;

        private SpellVfxHandle lastShield;
        private long nextRequestId = 1;

        private void Awake()
        {
            if (director == null) director = GetComponent<SpellVfxDirector>();
            if (previewCamera == null) previewCamera = Camera.main;
        }

        private void OnGUI()
        {
            if (!showRuntimeControls || director == null) return;
            GUILayout.BeginArea(new Rect(18f, 18f, 230f, 245f), GUI.skin.box);
            GUILayout.Label("Gameplay VFX Preview");
            if (GUILayout.Button("1  Rune Beam")) PlayRuneBeam();
            if (GUILayout.Button("2  Fire Zone")) PlayFireZone();
            if (GUILayout.Button("3  Protego")) PlayProtego();
            if (GUILayout.Button("4  Heal")) PlayHeal();
            if (GUILayout.Button("Shield Hit")) PlayShieldHit();
            if (GUILayout.Button("Stop All")) director.StopAll(VfxStopMode.FadeOut);
            GUILayout.EndArea();
        }

        [ContextMenu("Play/Rune Beam")]
        public void PlayRuneBeam()
        {
            director?.Play(CreateRequest(SpellVfxId.RuneBeam));
        }

        [ContextMenu("Play/Fire Zone")]
        public void PlayFireZone()
        {
            director?.Play(CreateRequest(SpellVfxId.FireZone));
        }

        [ContextMenu("Play/Protego")]
        public void PlayProtego()
        {
            if (director == null) return;
            lastShield = director.Play(CreateRequest(SpellVfxId.Protego));
        }

        [ContextMenu("Play/Heal")]
        public void PlayHeal()
        {
            director?.Play(CreateRequest(SpellVfxId.Heal));
        }

        [ContextMenu("Play/Shield Hit")]
        public void PlayShieldHit()
        {
            if (director == null || !lastShield.IsValid || targetAnchor == null) return;
            director.PlayShieldHit(lastShield, targetAnchor.position + Vector3.forward * -0.9f, 1f);
        }

        private SpellVfxRequest CreateRequest(SpellVfxId id)
        {
            var request = SpellVfxRequest.Create(id, sourceAnchor, targetAnchor);
            request.targetPosition = targetAnchor != null ? targetAnchor.position : transform.position + Vector3.forward * 3f;
            request.targetNormal = Vector3.up;
            request.playerCamera = previewCamera;
            request.playerScreenCanvas = previewCanvas;
            request.requestId = nextRequestId++;
            return request;
        }
    }
}
