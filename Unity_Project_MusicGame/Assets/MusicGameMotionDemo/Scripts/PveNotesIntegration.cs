using System.Collections;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using MusicGame.MotionDemo.Notes;
using PveEnvironment;
using RhythmWand.GameplayVFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace MusicGame.MotionDemo
{
    /// <summary>Owns browser input and notes; PVE owns only scenery and visual feedback.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class PveNotesIntegration : MonoBehaviour
    {
        private static PveNotesIntegration instance;
        private readonly Camera[] wandCameras=new Camera[2];
        private readonly Camera[] baseCameras=new Camera[2];
        private readonly BrowserWandController[] wands=new BrowserWandController[2];
        private ShrinkingNoteGame game;
        private PveBattleSession battle;
        private bool bound;
        private bool returningToDesktop;
        private string appliedMode;
        private readonly NoteBossProgress[] bossProgress = { new NoteBossProgress(), new NoteBossProgress() };

        public static string PairPageUrl => DesktopOrigin + "/pair";

        private static string DesktopOrigin
        {
            get {
                int port;
                if(!int.TryParse(System.Environment.GetEnvironmentVariable("WAND_HTTP_PORT"),out port)||port<1||port>65535) port=8766;
                return "http://127.0.0.1:"+port;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()=>instance=null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if(instance==null && GameObject.Find("PVE_Environment")!=null)
                new GameObject("Browser Notes Integration").AddComponent<PveNotesIntegration>();
        }
        private void Awake()
        {
            instance=this;DontDestroyOnLoad(gameObject);
            battle=PveBattleSession.Instance;
            var receiver=gameObject.AddComponent<UdpReceiver>();
            var wandModelPrefab=Resources.Load<GameObject>("Wands/PlayerWandModel");
            if(wandModelPrefab==null)
                Debug.LogWarning("Custom wand prefab was not found at Resources/Wands/PlayerWandModel.prefab; using the built-in wand visual.");
            for(int p=0;p<2;p++) {
                int layer=30+p;
                var root=new GameObject("P"+(p+1)+" Wand View");root.transform.SetParent(transform,false);
                root.transform.position=new Vector3(p*20,1000,0);
                var cameraObject=new GameObject("P"+(p+1)+" Wand Overlay");cameraObject.transform.SetParent(root.transform,false);
                var cam=cameraObject.AddComponent<Camera>();wandCameras[p]=cam;
                cam.fieldOfView=75;cam.nearClipPlane=.05f;cam.farClipPlane=10;cam.cullingMask=1<<layer;
                cam.clearFlags=CameraClearFlags.Depth;
                var data=cam.GetUniversalAdditionalCameraData();data.renderType=CameraRenderType.Overlay;
                var arm=new GameObject("P"+(p+1)+" Browser Wand");arm.transform.SetParent(root.transform,false);
                wands[p]=arm.AddComponent<BrowserWandController>();wands[p].UseMainProjectTranslation();
                wands[p].Configure(receiver,"P"+(p+1),p==0?new Color(.3f,.7f,1):new Color(1,.5f,.3f),layer,cam,wandModelPrefab,true);
                wands[p].InitializeScreenAim();
            }
            var key=new GameObject("Wand Light");key.transform.SetParent(transform,false);
            var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.3f;
            light.cullingMask=(1<<30)|(1<<31);light.transform.rotation=Quaternion.Euler(45,-30,0);
            game=gameObject.AddComponent<ShrinkingNoteGame>();
            game.RoundReset += ResetBossProgress;
            game.Configure(wands[0],wandCameras[0],wands[1],wandCameras[1],fixedPlaytestRules: true);
            game.SpellCast+=OnSpellCast;
            game.SceneSelected+=ChangeScene;
            game.ReturnRequested += ReturnToSongSelect;
            game.MainMenuRequested += ReturnToMainMenu;
            game.ResultsReady += OpenResults;
            SceneManager.sceneLoaded+=OnSceneLoaded;
            StartCoroutine(BindScene());
        }
        private void OnSceneLoaded(Scene scene,LoadSceneMode mode) {bound=false;appliedMode=null;StartCoroutine(BindScene());}
        private IEnumerator BindScene()
        {
            // Wait for the source scene/session to finish configuring cameras and VFX.
            yield return null;
            battle=PveBattleSession.Instance;
            var environment=GameObject.Find("PVE_Environment");
            if(environment==null||battle==null) yield break;
            bool single=battle.Mode=="single";
            for(int p=0;p<2;p++) {
                var baseCamera=environment.transform.Find("PreviewOnly/Preview_P"+(p+1)+"Camera").GetComponent<Camera>();
                baseCameras[p]=baseCamera;
                baseCamera.cullingMask&=~((1<<30)|(1<<31));
                wands[p].SetModelMirrored(true);
                // 视口原点在左下；这里设置手持模型中立握姿下的可见杖尖位置。
                wands[p].SetScreenAimAnchor(new Vector2(.72f,.66f));
                var stack=baseCamera.GetUniversalAdditionalCameraData().cameraStack;
                if(stack==null) {Debug.LogError("PVE base renderer does not support camera stacking.");yield break;}
            }
            var nav=battle.GetComponent<PveBattleNavigation>();if(nav)nav.SetDebugControlsEnabled(false);
            ApplyPresentation(single);
            if(FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length==0) gameObject.AddComponent<AudioListener>();
            bound=true;
            Debug.Log("INTEGRATION READY: "+battle.CurrentSceneId+" / "+battle.Mode+" / browser LAN motion / authored chart");
        }
        private void ApplyPresentation(bool single)
        {
            for(int p=0;p<2;p++) {
                wandCameras[p].rect=p==0&&single?new Rect(0,0,1,1):new Rect(p*.5f,0,.5f,1);
                wandCameras[p].enabled=p==0||!single;
                var stack=baseCameras[p].GetUniversalAdditionalCameraData().cameraStack;
                stack.Clear();if(wandCameras[p].enabled)stack.Add(wandCameras[p]);
            }
            game.ConfigurePresentation(single?1:2);
            appliedMode=single?"single":"dual";
        }
        private void LateUpdate()
        {
            if(!bound||!battle) return;
            if(appliedMode!=battle.Mode) ApplyPresentation(battle.Mode=="single");
            for(int p=0;p<2;p++) battle.GetPlayerStats(p==0?"P1":"P2").SetValues(game.GetScore(p),game.GetCombo(p));
            UpdateBossProgress();
        }

        private void ResetBossProgress()
        {
            for (int p = 0; p < bossProgress.Length; p++)
            {
                bossProgress[p].Reset(game.BossDamagedScoreRatio);
                if (!bound || !battle || !battle.CombatVfx) continue;
                var form = battle.CombatVfx.GetBossForm(p == 0 ? "P1" : "P2");
                if (form && form.IsDamaged) form.SetNormalForm();
            }
        }

        private void UpdateBossProgress()
        {
            if (!battle.CombatVfx) return;
            int count = battle.Mode == "single" ? 1 : 2;
            for (int p = 0; p < count; p++)
            {
                bossProgress[p].Observe(game.GetScoreTotals(p));
                if (!bossProgress[p].IsReached) continue;
                // A scene switch creates new Boss objects while the player keeps the same round.
                var form = battle.CombatVfx.GetBossForm(p == 0 ? "P1" : "P2");
                if (form && !form.IsDamaged) form.SetDamagedForm();
            }
        }
        // AI辅助：按队友的联动设计，将谱面特效、对应玩家的杖尖视口位置和命中档位传给特效控制器。
        private void OnSpellCast(NoteJudgement result, SpellVfxId spell)
        {
            if(!bound||!battle||!battle.CombatVfx) return;
            int p=result.PlayerId=="P2"?1:0;
            var point=wandCameras[p].WorldToViewportPoint(wands[p].WandTipWorldPosition);
            battle.CombatVfx.SetCastViewport(result.PlayerId,new Vector2(point.x,point.y));
            var tier=NoteSpellDifficulty.ResolveTier(game.DefinitionOf(result.NoteId),result.Grade);
            battle.CombatVfx.Play(spell,result.PlayerId,tier);
        }
        private void ChangeScene(int index)
        {
            if(!battle||battle.Loading) return;
            game.PauseForSceneChange();bound=false;
            if(battle.CurrentSceneId==PveBattleSession.SceneIds[index]) {bound=true;return;}
            battle.SwitchScene(PveBattleSession.SceneIds[index]);
        }
        private void ReturnToMainMenu()
        {
            StartCoroutine(ShowDesktopPage("menu", "{}", DesktopOrigin + "/?menu=1", true));
        }
        private void ReturnToSongSelect()
        {
            string fallback = PairPageUrl + "?select=1&mode=" + (battle.Mode == "single" ? "single" : "dual");
            StartCoroutine(ShowDesktopPage("select", "{}", fallback, true));
        }
        private void OpenResults(string json)
        {
            string fallback = DesktopOrigin + "/results?result=" + System.Uri.EscapeDataString(json);
            StartCoroutine(ShowDesktopPage("results", json, fallback, !Application.isEditor));
        }
        private IEnumerator ShowDesktopPage(string view, string json, string fallback, bool leaveGame)
        {
            if (returningToDesktop) yield break;
            returningToDesktop = true;
            var key = System.Environment.GetEnvironmentVariable("WAND_DESKTOP_RETURN_KEY");
            bool received = false;
            if (!string.IsNullOrEmpty(key))
            {
                var delivery = NotifyDesktop(DesktopOrigin + "/battle/return/" + view, key, json);
                while (!delivery.IsCompleted) yield return null;
                received = delivery.Status == TaskStatus.RanToCompletion && delivery.Result;
            }
            if (!received) Application.OpenURL(fallback);
            if (leaveGame) battle.ReturnToMenu();
            else returningToDesktop = false;
        }
        private static async Task<bool> NotifyDesktop(string url, string key, string json)
        {
            try
            {
                using (var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }))
                using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
                {
                    client.Timeout = System.TimeSpan.FromSeconds(8);
                    client.DefaultRequestHeaders.Add("X-Wand-Return-Key", key);
                    using (var response = await client.PostAsync(url, content).ConfigureAwait(false))
                        return response.StatusCode == HttpStatusCode.NoContent;
                }
            }
            catch (HttpRequestException) { return false; }
            catch (System.OperationCanceledException) { return false; }
        }
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (game) game.RoundReset -= ResetBossProgress;
            if (instance == this) instance = null;
        }
    }
}
