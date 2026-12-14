using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Objective = CarentanMission.Objective;
using Phase = CarentanMission.Phase;

[DisallowMultipleComponent]
public sealed class CommanderMapView : MonoBehaviour
{
	[SerializeField] private CrewInteract interaction;
	[SerializeField] private CrewDevice mapDevice;
	[SerializeField] private TankTestMode mode;
	[SerializeField] private CrewLook look;

	[SerializeField] private GameObject screen;
	[SerializeField] private RawImage map;
	[SerializeField] private AspectRatioFitter mapAspect;
	[SerializeField] private RectTransform ally;
	[SerializeField] private RectTransform goal;
	[SerializeField] private RectTransform ping;
	[SerializeField] private Text heading;
	[SerializeField] private Text entryText;
	[SerializeField] private Text targetText;
	[SerializeField] private Text returnText;
	[SerializeField] private GameObject entryCheck;
	[SerializeField] private GameObject targetCheck;
	[SerializeField] private GameObject returnCheck;

	[SerializeField] private RawImage board;
	[SerializeField] private RectTransform boardAlly;
	[SerializeField] private RectTransform boardGoal;
	[SerializeField] private Image boardPing;

	[SerializeField] private Color highlight = new(1f, .83f, .47f);
	[SerializeField] private Color completed = new(.61f, .9f, .78f);
	[SerializeField] private Color dimmed = new(.61f, .66f, .66f);
	[SerializeField, Min(1f)] private float pickRadius = 18f;

	private CarentanDrive drive;
	private Camera mapCamera;
	private NetworkRunner runner;
	private MissionRunner mission;
	private TankPingSync crewPings;
	private LayerMask groundMask;
	private Transform tiger;
	private Image pingImage;
	private Color groundTint;
	private Font mapFont;
	private Phase shownPhase;

	public bool IsOpen => screen != null && screen.activeSelf;
	internal bool IsBound => runner != null;
	internal bool NeedsMap => IsOpen || CanShowBoard;

	private bool CanOpen => isActiveAndEnabled && drive != null && mapCamera != null && map.texture != null
		&& mode.CanApply && mode.IsInterior && !mode.IsObserving && !interaction.IsObserving
		&& interaction.View != null && interaction.View.isActiveAndEnabled;

	private bool CanShowBoard => board != null && board.texture != null && CanOpen && !IsOpen
		&& !mode.IsUsingSight && mapDevice.CanUse(interaction.Crew);

	internal void Bind(CarentanDrive source, Camera camera, Transform player, LayerMask ground,
		NetworkRunner session, MissionRunner progress, TankPingSync pings)
	{
		Unbind();
		drive = source;
		mapCamera = camera;
		runner = session;
		tiger = player;
		groundMask = ground;
		crewPings = pings;

		mission = progress;
		if (mission != null) mission.ProgressChanged += ApplyProgress;
		ApplyProgress(mission != null ? mission.Progress : default);

		if (camera == null || camera.targetTexture == null) return;

		RenderTexture texture = camera.targetTexture;
		map.texture = texture;
		if (board != null) board.texture = texture;
		mapAspect.aspectRatio = (float)texture.width / texture.height;
		camera.aspect = mapAspect.aspectRatio;
	}

	internal void Unbind()
	{
		Close();
		crewPings = null;
		if (ping != null) ping.gameObject.SetActive(false);
		if (boardPing != null) boardPing.gameObject.SetActive(false);
		if (mission != null) mission.ProgressChanged -= ApplyProgress;
		mission = null;
		drive = null;
		mapCamera = null;
		runner = null;
		tiger = null;
		if (map != null) map.texture = null;
		if (board != null)
		{
			board.gameObject.SetActive(false);
			board.texture = null;
		}
	}

	internal bool TrySetTargetPing(TankTarget target)
	{
		return isActiveAndEnabled && crewPings != null && IsEnemy(target)
			&& crewPings.RequestTarget(target.Health.Object.Id);
	}

	private void Awake()
	{
		if (ping != null && ping.TryGetComponent(out pingImage)) groundTint = pingImage.color;
	}

	private void OnEnable() => interaction.UseChanged += OnUseChanged;

	private void OnDisable()
	{
		interaction.UseChanged -= OnUseChanged;
		Close();
		if (board != null) board.gameObject.SetActive(false);
	}

	private void OnDestroy()
	{
		if (mission != null) mission.ProgressChanged -= ApplyProgress;
		if (mapFont != null) Destroy(mapFont);
	}

	private void OnUseChanged(CrewDevice device, bool active)
	{
		if (device != mapDevice || drive == null) return;
		if (!active)
		{
			Hide();
			return;
		}
		if (!CanOpen)
		{
			interaction.StopUse();
			return;
		}

		if (mapFont == null)
		{
			mapFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans KR", "Arial" }, 32);
			heading.font = targetText.font = returnText.font = mapFont;
			if (entryText != null) entryText.font = mapFont;
		}

		if (entryText != null) entryText.text = drive.MissionEntryText;
		targetText.text = drive.MissionTargetText;
		returnText.text = drive.MissionReturnText;
		ApplyProgress(mission != null ? mission.Progress : default);
		look.SetLookPaused(true);
		screen.SetActive(true);
	}

	private void Close()
	{
		if (!IsOpen) return;
		Hide();
		if (interaction.Active == mapDevice) interaction.StopUse();
	}

	private void Hide()
	{
		screen.SetActive(false);
		look.SetLookPaused(false);
	}

	private void LateUpdate()
	{
		if (IsOpen && (!CanOpen || interaction.Active != mapDevice)) Close();

		bool showBoard = CanShowBoard;
		if (board != null && board.gameObject.activeSelf != showBoard) board.gameObject.SetActive(showBoard);
		if (showBoard)
		{
			UpdateMarkers(board.rectTransform.rect, boardAlly, boardGoal, boardPing.rectTransform, boardPing);
			return;
		}
		if (!IsOpen) return;

		UpdateMarkers(map.rectTransform.rect, ally, goal, ping, pingImage);
	}

	private void UpdateMarkers(Rect rect, RectTransform allyMarker, RectTransform goalMarker,
		RectTransform pingMarker, Image tint)
	{
		bool hasGoal = drive.TryGetMissionPoint(out Vector3 point);
		if (drive.MissionPhase == Phase.DestroyTarget && drive.MissionTarget != null)
			point = drive.MissionTarget.transform.position;
		SetMarker(goalMarker, rect, hasGoal, point);

		if (IsOpen) ReadPing();

		if (pingMarker != null)
		{
			bool hasTarget = TryGetTargetPing(out TankTarget target);
			bool hasGround = TryGetGroundPing(out Vector3 pingPoint);
			if (hasTarget) pingPoint = target.GroundPoint.position;

			if (tint != null) tint.color = hasTarget ? highlight : groundTint;
			SetMarker(pingMarker, rect, hasTarget || hasGround, pingPoint);
		}

		SetMarker(allyMarker, rect, tiger != null, tiger != null ? tiger.position : default);
		if (tiger == null) return;

		Vector3 forward = mapCamera.transform.InverseTransformDirection(tiger.forward);
		float angle = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
		allyMarker.localRotation = Quaternion.Euler(0f, 0f, -angle);
	}

	public bool TryGetGroundPing(out Vector3 point)
	{
		point = default;
		return crewPings != null && crewPings.TryGetGround(out point);
	}

	public bool TryGetTargetPing(out TankTarget target)
	{
		target = null;
		return crewPings != null && crewPings.TryGetTarget(out target);
	}

	internal bool TryGetCrewPing(out Vector3 point, out int metres, out bool enemy)
	{
		point = default;
		metres = 0;
		enemy = false;
		if (tiger == null) return false;

		enemy = TryGetTargetPing(out TankTarget target);
		if (!enemy && !TryGetGroundPing(out point)) return false;

		Vector3 rangePoint = enemy ? target.GroundPoint.position : point;
		Vector3 offset = rangePoint - tiger.position;
		metres = Mathf.RoundToInt(new Vector2(offset.x, offset.z).magnitude);
		if (enemy) point = target.AimPoint.position;
		return true;
	}

	private void ReadPing()
	{
		Mouse mouse = Mouse.current;
		if (!Application.isFocused || mouse == null || crewPings == null) return;

		bool clear = mouse.rightButton.wasPressedThisFrame;
		if (!clear && !mouse.leftButton.wasPressedThisFrame) return;

		Vector2 screenPoint = mouse.position.ReadValue();
		RectTransform image = map.rectTransform;
		Rect rect = image.rect;
		// The map uses a screen-space overlay canvas.
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(image, screenPoint, null, out Vector2 local)
			|| !rect.Contains(local)) return;

		if (clear)
		{
			crewPings.RequestClear();
			return;
		}

		TankTarget target = goal.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(goal, screenPoint)
			? GetGoalTarget() : FindEnemy(local, rect);
		if (TrySetTargetPing(target)) return;

		Vector2 uv = Rect.PointToNormalized(rect, local);
		Ray ray = mapCamera.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
		PhysicsScene world = mapCamera.gameObject.scene.GetPhysicsScene();
		float range = mapCamera.farClipPlane - mapCamera.nearClipPlane;
		if (!world.Raycast(ray.origin, ray.direction, out RaycastHit hit, range, groundMask, QueryTriggerInteraction.Ignore)) return;

		crewPings.RequestGround(hit.point);
	}

	private TankTarget GetGoalTarget()
	{
		TankHealth commander = drive.MissionTarget;
		return shownPhase == Phase.DestroyTarget && commander != null
			&& commander.TryGetComponent(out TankTarget target) && IsEnemy(target) ? target : null;
	}

	private TankTarget FindEnemy(Vector2 local, Rect rect)
	{
		TankTarget nearest = null;
		float bestDistance = pickRadius * pickRadius;
		var candidates = TankTarget.Candidates;
		for (int i = 0; i < candidates.Count; i++)
		{
			TankTarget candidate = candidates[i];
			if (!IsEnemy(candidate) || !TryProject(candidate.GroundPoint.position, rect, out Vector2 center)) continue;

			float distance = (center - local).sqrMagnitude;
			if (distance >= bestDistance) continue;

			nearest = candidate;
			bestDistance = distance;
		}
		return nearest;
	}

	private bool IsEnemy(TankTarget target)
	{
		return runner != null && target != null && target.IsEnemy && target.CanTarget
			&& target.Health.Object != null && target.Health.Object.IsValid && target.Health.Runner == runner;
	}

	private void ApplyProgress(MissionProgress progress)
	{
		shownPhase = CarentanMission.GetPhase(progress);
		var done = (Objective)progress.Completed;

		heading.text = shownPhase switch
		{
			Phase.Succeeded => "임무 성공",
			Phase.Failed => "임무 실패",
			_ => "임무"
		};
		heading.color = shownPhase == Phase.Succeeded ? completed
			: shownPhase == Phase.Failed ? new Color(1f, .56f, .50f) : Color.white;
		ShowObjective(entryText, entryCheck, (done & Objective.Entry) != 0, shownPhase == Phase.EnterTown);
		ShowObjective(targetText, targetCheck, (done & Objective.Target) != 0, shownPhase == Phase.DestroyTarget);
		ShowObjective(returnText, returnCheck, (done & Objective.Return) != 0, shownPhase == Phase.ReturnSouth);
	}

	private void ShowObjective(Text label, GameObject check, bool done, bool active)
	{
		if (label != null) label.color = done ? completed : active ? highlight : dimmed;
		if (check != null) check.SetActive(done);
	}

	private void SetMarker(RectTransform marker, Rect rect, bool available, Vector3 world)
	{
		Vector2 local = default;
		bool visible = available && TryProject(world, rect, out local);
		if (marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
		if (visible) marker.anchoredPosition = local - rect.center;
	}

	private bool TryProject(Vector3 world, Rect rect, out Vector2 local)
	{
		Vector3 point = mapCamera.WorldToViewportPoint(world);
		local = Rect.NormalizedToPoint(rect, point);
		return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
	}
}
