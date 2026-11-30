using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Manual session link checks. Never saves scene or prefab assets.</summary>
[InitializeOnLoad]
public static class TankLinkDebug
{
	private const string BindPath = "Tools/Tank/Scene Link/Bind Session APIs (Play Mode)";
	private const string UnbindPath = "Tools/Tank/Scene Link/Unbind Session APIs (Play Mode)";
	private const string ReportPath = "Tools/Tank/Scene Link/Report Presentation Bindings (Play Mode)";
	private const string SessionPath = "Tools/Tank/Scene Link/Report Session Readiness (Play Mode)";
	private const string LoadPath = "Tools/Tank/Scene Link/Load Interior (Play Mode)";
	private const string PreviewPath = "Tools/Tank/Scene Link/Play With TempInterior";
	private const string TestWorld = "Assets/TankPrototype/Scenes/TankTest.unity";
	private const string CarentanWorld = "Assets/TankPrototype/Scenes/Carentan.unity";

	static TankLinkDebug()
	{
		EditorApplication.playModeStateChanged += state =>
		{
			if (state == PlayModeStateChange.EnteredEditMode)
				SessionState.EraseString(TankSceneLink.TempInteriorPreviewKey);
		};
	}

	[MenuItem(PreviewPath)]
	private static void PlayWithTempInterior()
	{
		string world = SceneManager.GetActiveScene().path;
		if (world != TestWorld && world != CarentanWorld)
		{
			if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
			world = TestWorld;
			EditorSceneManager.OpenScene(world, OpenSceneMode.Single);
		}

		SessionState.SetString(TankSceneLink.TempInteriorPreviewKey, world);
		EditorApplication.EnterPlaymode();
	}

	[MenuItem(PreviewPath, true)]
	private static bool CanPreview() => !EditorApplication.isPlayingOrWillChangePlaymode
		&& AssetDatabase.LoadAssetAtPath<SceneAsset>(TankSceneLink.TempInteriorPath) != null;

	[MenuItem(SessionPath)]
	public static void ReportSession()
	{
		TankSceneLink link = GetLink();
		SessionJoinInit session = link.Session;
		Debug.Log($"[TankLinkDebug] Stage={link.CurrentStage}, Ready={link.IsReady}, "
			+ $"Session={session?.CurrentState}, Started={session != null && session.StartSucceeded}, SceneLoaded={session != null && session.HasSceneLoaded}, "
			+ $"SceneReady={session != null && session.IsSceneReady}, Target={session?.TargetScenePath}, "
			+ $"Interior={link.InteriorPath}, Loading={link.IsLoading}, Unloading={link.IsUnloading}, Owned={link.OwnsInterior}, "
			+ $"JoystickAimDeferred={link.JoystickAimDeferred}, Error={link.LastError ?? session?.LastError}.", link);
	}

	[MenuItem(ReportPath)]
	public static void ReportPresentation()
	{
		TankSceneLink link = GetLink();
		if (link.Interior == null)
		{
			Debug.Log($"[TankLinkDebug] Interior is not acquired. Stage={link.CurrentStage}, Path={link.InteriorPath}, Error={link.LastError}.", link);
			return;
		}
		var fields = new SerializedObject(link.Interior);
		var driver = (DriverScreen)fields.FindProperty("driverScreen").objectReferenceValue;
		var breech = (TankBreech)fields.FindProperty("breech").objectReferenceValue;
		var joystick = (TankJoystick)fields.FindProperty("joystick").objectReferenceValue;
		var hud = (CrewInteractHud)fields.FindProperty("interactionHud").objectReferenceValue;
		var external = new SerializedObject(link);
		var tankHud = (TankKeyboardDebug)external.FindProperty("tankHud").objectReferenceValue;

		Debug.Log($"[TankLinkDebug] U05 references: DriverFeed={driver != null && driver.Feed != null}, "
			+ $"GunnerFeed={link.Interior.Sight != null && link.Interior.Sight.Feed != null}, BreechGun={breech != null && breech.Gun != null}, "
			+ $"JoystickControl={joystick != null && joystick.Control != null}, JoystickAim={joystick != null && joystick.Aim != null}, "
			+ $"HudControl={hud != null && hud.Control != null}, HudCrew={tankHud != null && tankHud.Crew != null}. "
			+ "Read-only report; no reference is repaired or rebound.", link);
	}

	[MenuItem(LoadPath)]
	public static void LoadInterior()
	{
		TankSceneLink link = GetLink();
		if (!link.LoadInterior()) throw new InvalidOperationException(link.LastError ?? "The interior load request was rejected.");
		Debug.Log($"[TankLinkDebug] Interior requested. Stage={link.CurrentStage}, Path={link.InteriorPath}.", link);
	}

	[MenuItem(BindPath)]
	public static void BindInput()
	{
		TankSceneLink link = GetLink();
		if (!link.Bind(link.Interior))
			throw new InvalidOperationException(link.LastError ?? "The session or designated tank is not ready.");
		Debug.Log($"[TankLinkDebug] U06 Stage={link.CurrentStage}, Ready={link.IsReady}, JoystickAimDeferred={link.JoystickAimDeferred}.", link);
	}

	[MenuItem(UnbindPath)]
	public static void UnbindInput()
	{
		TankSceneLink link = GetLink();
		link.Unbind();
		Debug.Log("[TankLinkDebug] Connection released; input remains blocked and the exterior view is restored.", link);
	}

	[MenuItem(BindPath, true)]
	[MenuItem(UnbindPath, true)]
	[MenuItem(ReportPath, true)]
	[MenuItem(SessionPath, true)]
	[MenuItem(LoadPath, true)]
	private static bool CanDebug()
	{
		GameObject selected = Selection.activeGameObject;
		return EditorApplication.isPlaying && selected != null && selected.scene.IsValid()
			&& selected.GetComponent<TankSceneLink>() != null;
	}

	private static TankSceneLink GetLink()
	{
		if (!CanDebug()) throw new InvalidOperationException("In Play Mode, select the scene object with TankSceneLink (NetworkAsset in TankTest).");
		return Selection.activeGameObject.GetComponent<TankSceneLink>();
	}
}
