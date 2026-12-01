using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Editor
{
    public sealed class DebugWindow : EditorWindow
    {
        const string PendingKey = "pvs-debug-test-pending";

        [SerializeField] int gold = 1000, clearedCount, testStage, testBranch = 1;
        [SerializeField] bool withBonus, deployAnywhere = true;

        static readonly string[] BranchChoices = { "없음", "1번 갈래", "2번 갈래", "3번 갈래", "지금 저장" };
        const int SavedChoice = 4;

        public static void Open() => GetWindow<DebugWindow>("디버그");

        static Campaign Current
        {
            get { App.Ensure(DataAssetsBuilder.Root()); return App.Campaign; }
        }

        static void Apply(Campaign next)
        {
            App.UseCampaign(next);
            var scene = SceneManager.GetActiveScene().name;
            if (EditorApplication.isPlaying && scene != App.BattleScene) SceneManager.LoadScene(scene);
        }

        void OnGUI()
        {
            var c = Current;
            var stages = Campaign.Stages;
            EditorGUILayout.HelpBox($"저장: 은화 {c.Gold} · 깬 장 {c.Cleared.Count}/{stages.Length} · 보너스 {c.BonusDone.Count} · 강화 {c.Upgrades.Count}/{GameData.Upgrades.Length}"
                + (EditorApplication.isPlaying ? "\n플레이 중: 바꾸면 지금 화면(전투 밖)을 다시 연다" : ""), MessageType.None);

            EditorGUILayout.LabelField("은화", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                gold = Mathf.Max(0, EditorGUILayout.IntField(gold));
                if (GUILayout.Button("설정")) Apply(DebugCheats.With(c, gold: gold));
                if (GUILayout.Button("+1000")) Apply(DebugCheats.With(c, gold: c.Gold + 1000));
            }

            EditorGUILayout.LabelField("진도", EditorStyles.boldLabel);
            clearedCount = EditorGUILayout.IntSlider(new GUIContent("깬 장 수", "처음부터 앞의 이만큼을 깬 원정으로 바꾼다. 은화는 그 장들의 보상, 병영 강화는 비운다"), Mathf.Min(clearedCount, stages.Length), 0, stages.Length);
            withBonus = EditorGUILayout.Toggle("보너스도 받은 것으로", withBonus);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("진도 적용")) Apply(DebugCheats.Progress(clearedCount, withBonus));
                if (GUILayout.Button("모두 깸")) Apply(DebugCheats.Progress(stages.Length, withBonus));
                if (GUILayout.Button("처음부터") && EditorUtility.DisplayDialog("원정 초기화", "은화·진도·강화를 모두 지웁니다.", "지우기", "취소"))
                    Apply(new Campaign());
            }

            EditorGUILayout.LabelField("강화", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("갈래 받기", "은화를 쓰지 않고 모든 병종이 그 번호의 갈래를 고른 것으로 한다"), GUILayout.Width(60));
                for (var n = 1; n <= 3; n++)
                    if (GUILayout.Button(n.ToString())) Apply(DebugCheats.With(c, ups: DebugCheats.Branch(n)));
                if (GUILayout.Button("비우기")) Apply(DebugCheats.With(c, ups: new string[0]));
            }

            EditorGUILayout.LabelField("테스트 전투", EditorStyles.boldLabel);
            var all = GameData.Stages;
            testStage = EditorGUILayout.Popup("장 (지형·적)", Mathf.Min(testStage, all.Length - 1), all.Select(s => s.Id).ToArray());
            deployAnywhere = EditorGUILayout.Toggle(new GUIContent("빈 평지 어디나 배치", "끄면 그 장의 배치 구역만"), deployAnywhere);
            testBranch = EditorGUILayout.Popup(new GUIContent("강화", "모든 병종이 고른 번호의 갈래를 가진 채 싸운다"), testBranch, BranchChoices);
            EditorGUILayout.HelpBox("모든 병종, 인원·은 " + DebugCheats.NoCap + ". 데모로 돌아 저장하지 않는다. 다시 하기·다시 배치는 같은 설정으로.", MessageType.None);
            if (GUILayout.Button(EditorApplication.isPlaying ? "테스트 전투 시작" : "플레이하고 테스트 전투 시작"))
            {
                if (EditorApplication.isPlaying) StartTest();
                else { SessionState.SetBool(PendingKey, true); EditorApplication.EnterPlaymode(); }
            }

            EditorGUILayout.LabelField("VFX", EditorStyles.boldLabel);
            fxChoice = EditorGUILayout.Popup(new GUIContent("이펙트", "docs/art/vfx.md 3. 표적 = 뱀파이어와 가장 가까운 아군"), fxChoice, Previews.Select(p => p.name).ToArray());
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                if (GUILayout.Button("VFX 보기")) PreviewFx(Previews[fxChoice].play);
        }

        [SerializeField] int fxChoice;

        static Vector3 Body(UnitView u) => u.transform.position + Vector3.up * (u.Height * 0.6f);

        // (target, vampire, art)
        static readonly (string name, System.Action<UnitView, UnitView, ArtCatalog> play)[] Previews =
        {
            ("1·2 흡혈·흡혈 회복", (t, v, a) => { GroundFx.Drain(t.transform.position, v.transform.position, 1.56f); GroundFx.Feed(v.transform.position, 1f); }),
            ("3 변이", (t, v, a) => BattleFx.Rise(t.transform.position)),
            ("4 근접 타격", (t, v, a) => BattleFx.MeleeHit(Body(t))),
            ("5 원거리 타격", (t, v, a) => BattleFx.RangedHit(Body(t))),
            ("6·15·17·18 흙먼지 (죽음·매장·봉분·증원·문)", (t, v, a) => BattleFx.Earth(t.transform.position)),
            ("7 큰 피해 (피)", (t, v, a) => { BattleFx.MeleeHit(Body(t)); BattleFx.Wound(Body(t), false); }),
            ("7 큰 피해 (하수인 뼛가루)", (t, v, a) => { BattleFx.MeleeHit(Body(t)); BattleFx.Wound(Body(t), true); }),
            ("8 은탄", (t, v, a) => { BattleFx.MeleeHit(Body(v)); BattleFx.SilverHit(Body(v)); }),
            ("9 비산", (t, v, a) => BattleFx.Splash(Body(t))),
            ("10 흡혈 실패", (t, v, a) => BattleFx.Repel(v.transform.position, 1f)),
            ("11 치료", (t, v, a) => BattleFx.Heal(t.transform.position, 1f)),
            ("12 처형", (t, v, a) => BattleFx.Execute(Body(t))),
            ("13 관 열림", (t, v, a) => BattleFx.Wake(v.transform.position, a.bats)),
            ("14 늑대 변신", (t, v, a) => BattleFx.Shift(Body(t))),
            ("16 달 기욺", (t, v, a) => BattleFx.Rite(t.transform.position)),
            ("19 함정", (t, v, a) => BattleFx.Trap(t.transform.position)),
        };

        static void PreviewFx(System.Action<UnitView, UnitView, ArtCatalog> play)
        {
            var view = FindFirstObjectByType<BattleView>();
            var vampire = view != null && view.Battle?.Vampire != null ? view.ViewOf(view.Battle.Vampire.Id) : null;
            if (vampire == null) { Debug.Log("VFX 보기: 뱀파이어가 있는 전투가 아니다"); return; }
            var ally = view.Battle.Allies.Select(u => view.ViewOf(u.Id)).Where(v => v != null)
                .OrderBy(v => (v.transform.position - vampire.transform.position).sqrMagnitude).FirstOrDefault();
            if (ally == null) { Debug.Log("VFX 보기: 아군이 없다"); return; }
            play(ally, vampire, view.board.art);
        }

        // Play mode reloads the domain, so the request crosses it in SessionState; App.Campaign is set once the first scene's Start ran.
        void Update()
        {
            if (!EditorApplication.isPlaying || App.Campaign == null || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            StartTest();
        }

        void StartTest()
        {
            var all = GameData.Stages;
            var from = all[Mathf.Clamp(testStage, 0, all.Length - 1)];
            var ups = testBranch == SavedChoice ? App.Campaign.Upgrades.ToArray() : testBranch == 0 ? null : DebugCheats.Branch(testBranch);
            App.GoBattle(DebugCheats.TestStage(from, deployAnywhere), demo: true, demoUpgrades: ups);
        }
    }
}
