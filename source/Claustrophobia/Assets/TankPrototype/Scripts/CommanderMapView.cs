using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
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
	[SerializeField] private Text targetText;
	[SerializeField] private Text returnText;
	[SerializeField] private GameObject targetCheck;
	[SerializeField] private GameObject returnCheck;

	[SerializeField] private Color highlight = new(1f, .83f, .47f);
	[SerializeField] private Color completed = new(.61f, .9f, .78f);
	[SerializeField] private Color dimmed = new(.61f, .66f, .66f);

	private CarentanDrive drive;
	private Camera mapCamera;
	private LayerMask groundMask;
	private Vector3? groundPing;
	private Transform tiger;
	private Font mapFont;
	private Phase shownPhase;

	public bool IsOpen => screen != null && screen.activeSelf;

	private bool CanOpen => isActiveAndEnabled && drive != null && mapCamera != null && map.texture != null
		&& mode.CanApply && mode.IsInterior && !mode.IsObserving && !interaction.IsObserving
		&& interaction.View != null && interaction.View.isActiveAndEnabled;

	internal void Bind(CarentanDrive source, Camera camera, Transform player, LayerMask ground)
	{
		Unbind();
		drive = source;
		mapCamera = camera;
		tiger = player;
		groundMask = ground;
		if (camera == null || camera.targetTexture == null) return;

		RenderTexture texture = camera.targetTexture;
		map.texture = texture;
		mapAspect.aspectRatio = (float)texture.width / texture.height;
		camera.aspect = mapAspect.aspectRatio;
	}

	internal void Unbind()
	{
		Close();
		groundPing = null;
		if (ping != null) ping.gameObject.SetActive(false);
		drive = null;
		mapCamera = null;
		tiger = null;
		map.texture = null;
	}

	private void OnEnable() => interaction.UseChanged += OnUseChanged;

	private void OnDisable()
	{
		interaction.UseChanged -= OnUseChanged;
		Close();
	}

	private void OnDestroy()
	{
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
		}

		targetText.text = drive.MissionTargetText;
		returnText.text = drive.MissionReturnText;
		ShowPhase();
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
		if (!IsOpen) return;
		if (!CanOpen || interaction.Active != mapDevice)
		{
			Close();
			return;
		}

		if (shownPhase != drive.MissionPhase) ShowPhase();
		Mouse mouse = Mouse.current;
		if (Application.isFocused && mouse != null && mouse.leftButton.wasPressedThisFrame)
			TryPing(mouse.position.ReadValue());

		SetMarker(goal, drive.TryGetMissionPoint(out Vector3 point), point);
		SetMarker(ally, tiger != null, tiger != null ? tiger.position : default);
		if (ping != null) SetMarker(ping, TryGetGroundPing(out Vector3 ground), ground);
		if (tiger == null) return;

		Vector3 forward = mapCamera.transform.InverseTransformDirection(tiger.forward);
		float angle = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
		ally.localRotation = Quaternion.Euler(0f, 0f, -angle);
	}

	public bool TryGetGroundPing(out Vector3 point)
	{
		point = groundPing.GetValueOrDefault();
		return groundPing.HasValue;
	}

	private void TryPing(Vector2 screenPoint)
	{
		RectTransform image = map.rectTransform;
		Rect rect = image.rect;
		// The map uses a screen-space overlay canvas.
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(image, screenPoint, null, out Vector2 local)
			|| !rect.Contains(local)) return;

		Vector2 uv = Rect.PointToNormalized(rect, local);
		Ray ray = mapCamera.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
		PhysicsScene world = mapCamera.gameObject.scene.GetPhysicsScene();
		float range = mapCamera.farClipPlane - mapCamera.nearClipPlane;
		if (world.Raycast(ray.origin, ray.direction, out RaycastHit hit, range, groundMask, QueryTriggerInteraction.Ignore))
			groundPing = hit.point;
	}

	private void ShowPhase()
	{
		shownPhase = drive.MissionPhase;
		bool targetDone = shownPhase is Phase.ReturnSouth or Phase.Succeeded;
		bool targetActive = shownPhase is Phase.EnterTown or Phase.DestroyTarget;
		bool returned = shownPhase == Phase.Succeeded;

		heading.text = shownPhase is Phase.Succeeded or Phase.Failed ? drive.MissionObjective : "임무";
		heading.color = returned ? completed : shownPhase == Phase.Failed ? new Color(1f, .56f, .50f) : Color.white;
		targetText.color = targetDone ? completed : targetActive ? highlight : dimmed;
		returnText.color = returned ? completed : shownPhase == Phase.ReturnSouth ? highlight : dimmed;
		targetCheck.SetActive(targetDone);
		returnCheck.SetActive(returned);
	}

	private void SetMarker(RectTransform marker, bool available, Vector3 world)
	{
		Vector3 point = available ? mapCamera.WorldToViewportPoint(world) : default;
		bool visible = available && point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
		if (marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
		if (!visible) return;

		Rect rect = map.rectTransform.rect;
		marker.anchoredPosition = new Vector2((point.x - .5f) * rect.width, (point.y - .5f) * rect.height);
	}
}
