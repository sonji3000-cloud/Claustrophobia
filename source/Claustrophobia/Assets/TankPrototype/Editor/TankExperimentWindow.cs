using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Process = System.Diagnostics.Process;
using Settings = TankExperiment.Settings;

public sealed class TankExperimentWindow : EditorWindow
{
	private const string ScenePath = "Assets/TankPrototype/Scenes/TankAIIntegrationTest.unity";
	private const string Key = "TankExperiment.";
	private const string Active = Key + "active";
	private const string Status = Key + "status";
	private const string Folder = Key + "folder";
	private const string SavedScene = Key + "scene";
	private const string Complete = Key + "complete";
	private static TankExperiment experiment;
	private static double deadline;
	private static bool Running => SessionState.GetBool(Active, false);
	private static string PathToRun => SessionState.GetString(Folder, "");
	[SerializeField] private Settings settings = new() { EarlyExit = true, SkipDistant = true };
	private Vector2 scroll;
	private bool preview = true;

	[MenuItem("Tools/Tank AI/AI 실험 및 계측")]
	public static void ShowWindow()
	{
		var window = GetWindow<TankExperimentWindow>("AI 실험 및 계측");
		window.minSize = new Vector2(390, 510);
	}

	private void OnInspectorUpdate()
	{
		if (Running) Repaint();
	}

	private void OnGUI()
	{
		scroll = EditorGUILayout.BeginScrollView(scroll);
		GUILayout.Space(8);
		EditorGUILayout.LabelField("전차 AI  /  교전과 지휘관 보고", EditorStyles.boldLabel);
		using (new EditorGUI.DisabledScope(Running || EditorApplication.isPlayingOrWillChangePlaymode))
		{
			settings.Name = EditorGUILayout.TextField("실험 이름", settings.Name);
			settings.Total = EditorGUILayout.IntSlider("전체 전차", settings.Total, 1, 100);
			settings.Near = EditorGUILayout.IntSlider("근접 배치", settings.Near, 0, settings.Total);
			settings.Radius = EditorGUILayout.FloatField("근접 반경 (m)", settings.Radius);
			settings.Surround = EditorGUILayout.Popup("순찰 배치", settings.Surround ? 1 : 0,
				new[] { "한쪽 직선 순찰", "플레이어 중심 사방 분산" }) == 1;
			if (settings.Surround)
				EditorGUILayout.LabelField("순찰 시작 거리  50 / 80 / 110 / 140 m", EditorStyles.miniLabel);
			else
				settings.Offset = EditorGUILayout.FloatField("원거리 시작 X (m)", settings.Offset);
			settings.PatrolLod = EditorGUILayout.Toggle("원거리 순찰 LOD (60/55 m)", settings.PatrolLod);
			using (new EditorGUI.DisabledScope(!settings.PatrolLod))
			{
				settings.EarlyExit = EditorGUILayout.ToggleLeft("순찰 대기 틱 조기 종료", settings.EarlyExit);
				settings.SkipDistant = EditorGUILayout.ToggleLeft("100 m 이상 탐지 중단 · 95 m 이내 복귀", settings.SkipDistant);
			}
			settings.Cycle = EditorGUILayout.Popup("표적", settings.Cycle ? 1 : 0,
				new[] { "고정 · 기본 교전", "반복 이탈 · 재진입" }) == 1;
			EditorGUILayout.LabelField($"근접 {settings.Near}대   /   순찰 배치 {settings.Total - settings.Near}대   ·   전차가 스스로 교전 판단");
			preview = EditorGUILayout.Foldout(preview, "배치 확인  ·  위에서 본 시작 위치", true);
			if (preview && settings.Validate() == null) DrawLayout();

			GUILayout.Space(6);
			settings.Seconds = EditorGUILayout.IntField("회당 시간 (초)", settings.Seconds);
			settings.Repeats = EditorGUILayout.IntSlider("반복 횟수", settings.Repeats, 1, 10);
			EditorGUILayout.LabelField("수집 간격 5초   ·   64 Hz   ·   최초 예열 5초 제외", EditorStyles.miniLabel);
			GUILayout.Space(6);
			EditorGUILayout.LabelField("소요 시간 계측", EditorStyles.boldLabel);
			using (new EditorGUILayout.HorizontalScope())
			{
				settings.Sensor = GUILayout.Toggle(settings.Sensor, "탐지 (근접/순찰)");
				settings.Combat = GUILayout.Toggle(settings.Combat, "전투 행동");
				settings.Report = GUILayout.Toggle(settings.Report, "보고 및 수집");
			}
			settings.Weapons = EditorGUILayout.ToggleLeft("AI 사격 판단 및 주포 처리", settings.Weapons);
			settings.Verify = EditorGUILayout.ToggleLeft("전차 원본과 지휘관의 주요 사건·최신 상태 대조", settings.Verify);
			string reason = settings.Validate();
			if (reason != null) EditorGUILayout.HelpBox(reason, MessageType.Warning);
			using (new EditorGUI.DisabledScope(reason != null))
				if (GUILayout.Button("실험 실행", GUILayout.Height(30))) StartExperiment();
		}

		if (Running && GUILayout.Button("실험 중지")) EditorApplication.ExitPlaymode();
		string status = experiment?.Progress ?? SessionState.GetString(Status, "시험 장면을 Play Mode로 실행합니다. 분석에는 Python 3이 필요합니다.");
		EditorGUILayout.HelpBox(status, MessageType.Info);
		using (new EditorGUI.DisabledScope(!Directory.Exists(PathToRun)))
			if (GUILayout.Button("결과 폴더 열기")) EditorUtility.RevealInFinder(Path.Combine(PathToRun, "config.json"));
		EditorGUILayout.EndScrollView();
	}

	private void DrawLayout()
	{
		Rect rect = GUILayoutUtility.GetRect(1, 142, GUILayout.ExpandWidth(true));
		EditorGUI.DrawRect(rect, new Color(.10f, .13f, .16f));
		float scale = Mathf.Min(rect.width / 255, rect.height / 180);
		if (settings.Surround) scale = Mathf.Min(rect.width, rect.height) / 310;
		Vector2 origin = settings.Surround ? rect.center : rect.center + new Vector2(-72, 43) * scale;
		void Dot(Vector3 pos, Color color, float size)
		{
			Vector2 point = origin + new Vector2(pos.x, -pos.z) * scale;
			EditorGUI.DrawRect(new Rect(point.x - size / 2, point.y - size / 2, size, size), color);
		}
		Dot(Vector3.zero, Color.white, 7);
		for (int i = 0; i < settings.Total; i++)
			Dot(settings.Position(i), i < settings.Near ? new Color(1, .6f, .22f) : Color.cyan, 4);
		EditorGUILayout.LabelField("흰색  표적      주황  근접      하늘색  순찰 배치", EditorStyles.miniLabel);
	}

	// Batch entry uses the same settings, validation and Play Mode path as the button.
	public static void RunDefault()
	{
		if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
		var window = CreateInstance<TankExperimentWindow>();
		string[] args = Environment.GetCommandLineArgs();
		int index = Array.IndexOf(args, "-tankConfig");
		if (index >= 0)
		{
			// Older experiment files only enabled the original patrol LOD.
			window.settings = new Settings();
			JsonUtility.FromJsonOverwrite(File.ReadAllText(args[index + 1]), window.settings);
		}
		window.StartExperiment();
		DestroyImmediate(window);
	}

	private void StartExperiment()
	{
		try
		{
			if (Running || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
				throw new Exception("컴파일 또는 재생이 완료된 후 실행하세요.");
			if (settings.Validate() is string reason) throw new Exception(reason);
			for (int i = 0; i < SceneManager.sceneCount; i++)
				if (SceneManager.GetSceneAt(i).isDirty) throw new Exception("변경한 장면을 저장한 뒤 실행하세요.");
			var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
			if (!scene) throw new Exception(ScenePath);
			string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/TankExperiments",
				DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
			Directory.CreateDirectory(path);
			settings.Unity = Application.unityVersion;
			settings.Frequency = System.Diagnostics.Stopwatch.Frequency;
			settings.SensorBySlot = settings.Sensor;
			settings.EventBytes = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<EnemyEvent>();
			settings.SensorTick = settings.Sensor;
			File.WriteAllText(Path.Combine(path, "config.json"), JsonUtility.ToJson(settings, true));

			SessionState.SetString(Folder, path);
			SessionState.SetString(SavedScene, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) ?? "");
			SessionState.SetBool(Complete, false);
			SessionState.EraseString(Key + "error");
			SessionState.SetBool(Active, true);
			SessionState.SetString(Status, "시험 장면 여는 중");
			Debug.Log($"[TankExperiment] Start {path}");
			EditorSceneManager.playModeStartScene = scene;
			EditorApplication.EnterPlaymode();
		}
		catch (Exception e)
		{
			if (Running) RestoreScene();
			Finish(false, e.Message);
		}
	}

	[InitializeOnLoadMethod]
	private static void Hook()
	{
		EditorApplication.playModeStateChanged -= OnPlayMode;
		EditorApplication.playModeStateChanged += OnPlayMode;
	}

	private static void OnPlayMode(PlayModeStateChange state)
	{
		if (!Running) return;
		if (state == PlayModeStateChange.EnteredPlayMode)
		{
			try
			{
				var config = JsonUtility.FromJson<Settings>(File.ReadAllText(Path.Combine(PathToRun, "config.json")));
				deadline = EditorApplication.timeSinceStartup + 120 + 4 * config.Seconds * config.Repeats;
				experiment = new TankExperiment(config, PathToRun);
				Debug.Log($"[TankExperiment] Play Mode {SceneManager.GetActiveScene().path}");
				EditorApplication.update += Tick;
			}
			catch (Exception e) { Fail(e); }
		}
		else if (state == PlayModeStateChange.ExitingPlayMode)
		{
			EditorApplication.update -= Tick;
			experiment?.Dispose();
			experiment = null;
			RestoreScene();
		}
		else if (state == PlayModeStateChange.EnteredEditMode)
		{
			RestoreScene();
			if (SessionState.GetBool(Complete, false)) EditorApplication.delayCall += Analyze;
			else Finish(false, SessionState.GetString(Key + "error", "실험 중지 · 미완료 자료는 분석에서 제외했습니다."));
		}
	}

	private static void RestoreScene()
	{
		string path = SessionState.GetString(SavedScene, "");
		EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
	}

	private static void Tick()
	{
		try
		{
			if (!Application.isPlaying) return;
			if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("실험 시간 초과");
			if (EditorApplication.isPaused)
			{
				// The batch editor may pause on an indexing exception before the test starts.
				if (Application.isBatchMode && Time.frameCount < 15) EditorApplication.isPaused = false;
				return;
			}
			if (!experiment.Step()) return;
			EditorApplication.update -= Tick;
			SessionState.SetBool(Complete, true);
			SessionState.SetString(Status, "수집 완료 · 원자료 분석 중");
			EditorApplication.ExitPlaymode();
		}
		catch (Exception e) { Fail(e); }
	}

	private static void Fail(Exception e)
	{
		EditorApplication.update -= Tick;
		SessionState.SetString(Key + "error", e.ToString());
		EditorApplication.ExitPlaymode();
	}

	private static void Analyze()
	{
		try
		{
			string script = Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/TankExperiment/analyze.py"));
			File.Copy(script, Path.Combine(PathToRun, "analyze.py"));
			using var process = new Process();
			process.StartInfo = new System.Diagnostics.ProcessStartInfo
			{
				FileName = "python", WorkingDirectory = PathToRun,
				Arguments = "-I -B -X utf8 analyze.py", UseShellExecute = false, CreateNoWindow = true
			};
			process.Start();
			if (!process.WaitForExit(15000))
			{
				process.Kill();
				throw new TimeoutException("Python 분석 시간 초과");
			}
			string summary = File.ReadAllText(Path.Combine(PathToRun, "summary.txt"));
			Finish(process.ExitCode == 0, summary);
		}
		catch (Exception e)
		{
			Finish(false, $"분석 실패 · 원자료 폴더에서 Python 3으로 analyze.py를 실행하세요.\n{e.Message}");
		}
	}

	private static void Finish(bool ok, string message)
	{
		SessionState.SetBool(Active, false);
		SessionState.SetString(Status, message);
		Debug.Log($"[TankExperiment] {(ok ? "OK" : "FAILED")} {message}\n{PathToRun}");
		if (HasOpenInstances<TankExperimentWindow>()) GetWindow<TankExperimentWindow>().Repaint();
		if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
	}
}
