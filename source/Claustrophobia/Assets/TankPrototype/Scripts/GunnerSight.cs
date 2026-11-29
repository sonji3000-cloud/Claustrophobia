using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Shows the authored gunner camera feed on the interior sight.</summary>
[DisallowMultipleComponent]
public sealed class GunnerSight : MonoBehaviour
{
	private enum PingDisplay { None, Left, Right, Centre, Ground }

	[SerializeField] private Camera feed;
	[SerializeField] private Renderer display;

	[SerializeField, Range(1f, 179f)] private float minFov = 15f;
	[SerializeField, Range(1f, 179f)] private float maxFov = 55f;
	[Tooltip("FOV change in degrees per scroll tick.")]
	[SerializeField, Min(0f)] private float zoomStep = 5f;

	[SerializeField] private CommanderMapView commanderMap;
	[SerializeField] private TankCrew crew;
	[SerializeField] private RectTransform pingMarker;
	[SerializeField] private Text pingDistance;
	[SerializeField] private LayerMask pingBlockers;
	[SerializeField] private GameObject leftPingLight;
	[SerializeField] private GameObject rightPingLight;
	[SerializeField] private GameObject centrePingLight;

	private Transform tank;
	private int shownDistance = -1;
	private PingDisplay shownPing;

	public Camera Feed => feed;

	/// <summary>The camera must already target the display's authored RenderTexture.</summary>
	public bool Bind(Camera next, Transform hull = null)
	{
		if (!CanBind(next)) return false;
		tank = hull;
		if (feed == next) return true;

		if (isActiveAndEnabled && feed != null) feed.enabled = false;
		feed = next;
		if (isActiveAndEnabled) ApplyFeed();
		return true;
	}

	public bool CanBind(Camera next) => next != null && next.targetTexture != null && display != null
		&& display.sharedMaterial != null && display.sharedMaterial.mainTexture == next.targetTexture;

	public void Unbind()
	{
		if (isActiveAndEnabled) StopFeed();
		feed = null;
		tank = null;
	}

	private void OnEnable() => ApplyFeed();

	private void ApplyFeed()
	{
		bool active = feed != null && feed.targetTexture != null && display != null;

		if (feed != null) feed.enabled = active;
		if (display != null) display.enabled = active;

		if (active) feed.fieldOfView = Mathf.Clamp(feed.fieldOfView, minFov, maxFov);
	}

	public void ApplyZoom(float steps)
	{
		if (!isActiveAndEnabled || feed == null || !feed.isActiveAndEnabled || steps == 0f) return;

		float fov = Mathf.Clamp(feed.fieldOfView - steps * zoomStep, minFov, maxFov);
		if (feed.fieldOfView != fov) feed.fieldOfView = fov;
	}

	private void LateUpdate()
	{
		if (pingMarker == null || pingDistance == null) return;
		PingDisplay next = GetPingDisplay(out Vector3 viewport, out Vector3 world);
		SetPingDisplay(next);
		if (next != PingDisplay.Ground) return;

		Rect screen = ((RectTransform)pingMarker.parent).rect;
		pingMarker.anchoredPosition = Rect.NormalizedToPoint(screen, viewport);

		RectTransform label = pingDistance.rectTransform;
		float gap = pingMarker.rect.width * .5f + 8f;
		bool labelOnLeft = pingMarker.anchoredPosition.x + gap + label.rect.width > screen.xMax;
		pingDistance.alignment = labelOnLeft ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
		float labelY = Mathf.Clamp(pingMarker.anchoredPosition.y,
			screen.yMin + label.rect.height * .5f, screen.yMax - label.rect.height * .5f);
		label.anchoredPosition = new Vector2((labelOnLeft ? -1f : 1f) * (gap + label.rect.width * .5f),
			labelY - pingMarker.anchoredPosition.y);

		Vector3 offset = world - tank.position;
		int metres = Mathf.RoundToInt(new Vector2(offset.x, offset.z).magnitude);
		if (shownDistance == metres) return;
		shownDistance = metres;
		pingDistance.text = $"{metres} m";
	}

	private PingDisplay GetPingDisplay(out Vector3 viewport, out Vector3 point)
	{
		viewport = point = default;
		if (tank == null || crew == null || !crew.CanAim || feed == null || !feed.isActiveAndEnabled
			|| commanderMap == null || !commanderMap.TryGetGroundPing(out point)) return PingDisplay.None;

		viewport = feed.WorldToViewportPoint(point);
		if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f)
			return GetTurnCue(point);
		if (viewport.z < feed.nearClipPlane || viewport.z > feed.farClipPlane
			|| viewport.y < 0f || viewport.y > 1f) return PingDisplay.Centre;

		Ray sightRay = feed.ViewportPointToRay(viewport);
		// Stop just short of the selected ground surface so it does not hide its own marker.
		float distance = Vector3.Distance(sightRay.origin, point) - .05f;
		PhysicsScene world = feed.gameObject.scene.GetPhysicsScene();
		bool blocked = distance > 0f && world.Raycast(sightRay.origin, sightRay.direction, distance,
			pingBlockers, QueryTriggerInteraction.Ignore);
		return blocked ? PingDisplay.Centre : PingDisplay.Ground;
	}

	private PingDisplay GetTurnCue(Vector3 point)
	{
		Transform cameraPose = feed.transform;
		Vector3 direction = Vector3.ProjectOnPlane(point - cameraPose.position, Vector3.up);
		if (direction.sqrMagnitude < .0001f) return PingDisplay.Centre;

		Vector3 forward = Vector3.ProjectOnPlane(cameraPose.forward, Vector3.up);
		float turn = Vector3.SignedAngle(forward, direction, Vector3.up);
		// Both turns are nearly the same length directly behind the tank.
		if (Mathf.Abs(turn) > 175f && (shownPing is PingDisplay.Left or PingDisplay.Right))
			return shownPing;
		return turn <= 0f ? PingDisplay.Left : PingDisplay.Right;
	}

	private void SetPingDisplay(PingDisplay next)
	{
		if (shownPing == next) return;
		shownPing = next;
		if (pingMarker != null) pingMarker.gameObject.SetActive(next == PingDisplay.Ground);
		if (leftPingLight != null) leftPingLight.SetActive(next == PingDisplay.Left);
		if (rightPingLight != null) rightPingLight.SetActive(next == PingDisplay.Right);
		if (centrePingLight != null) centrePingLight.SetActive(next == PingDisplay.Centre);
	}

	private void OnDisable() => StopFeed();

	private void StopFeed()
	{
		if (feed != null) feed.enabled = false;
		if (display != null) display.enabled = false;
		SetPingDisplay(PingDisplay.None);
	}

	private void OnValidate()
	{
		minFov = Mathf.Clamp(minFov, 1f, 179f);
		maxFov = Mathf.Clamp(maxFov, minFov, 179f);
		zoomStep = Mathf.Max(0f, zoomStep);
	}
}
