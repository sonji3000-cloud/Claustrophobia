using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
[DefaultExecutionOrder(30)]
public sealed class MonitorPing : MonoBehaviour
{
	[SerializeField] private CommanderMapView map;
	[SerializeField] private TankCrew crew;
	[SerializeField] private TankTestMode mode;
	[SerializeField] private TankCrew.Role role;

	[SerializeField] private Image ring;
	[SerializeField] private Image centre;
	[SerializeField] private Text arrow;
	[SerializeField] private Text distance;
	[SerializeField] private LayerMask blockers;
	[SerializeField] private Color enemyTint = new(1f, .64f, .4f);

	private static readonly Dictionary<Camera, MonitorPing> feeds = new(2);

	private RectTransform screen;
	private Camera feed;
	private int shownMetres = -1;
	private float rearSide = 1f;

	private void Awake() => screen = (RectTransform)transform;
	private void OnEnable() => RegisterFeed();

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ClearFeeds() => feeds.Clear();

	internal void BindSight(Camera camera, CommanderMapView source, TankTestMode view, TankCrew commander)
	{
		map = source;
		mode = view;
		crew = commander;
		SetFeed(camera);
	}

	internal void SetFeed(Camera camera)
	{
		UnregisterFeed();
		feed = camera;
		if (feed == null) Hide();
		else RegisterFeed();
	}

	private void OnDisable()
	{
		UnregisterFeed();
		Hide();
	}

	private void RegisterFeed()
	{
		if (isActiveAndEnabled && feed != null) feeds[feed] = this;
	}

	private void UnregisterFeed()
	{
		if (!ReferenceEquals(feed, null) && feeds.TryGetValue(feed, out MonitorPing view) && view == this)
			feeds.Remove(feed);
	}

	internal static bool TryGetOutline(Camera camera, out TankTarget target)
	{
		target = null;
		return camera != null && feeds.TryGetValue(camera, out MonitorPing view) && view.CanShow
			&& view.map.TryGetTargetPing(out target);
	}

	private bool CanShow => feed != null && feed.isActiveAndEnabled && map != null
		&& crew != null && crew.CurrentRole == role && mode != null && mode.IsInterior && !mode.IsObserving
		&& (role != TankCrew.Role.Commander || mode.IsUsingSight);

	private void LateUpdate()
	{
		if (!CanShow || !map.TryGetCrewPing(out Vector3 point, out int metres, out bool enemy))
		{
			Hide();
			return;
		}

		Vector3 viewport = feed.WorldToViewportPoint(point);
		bool inside = viewport.z >= feed.nearClipPlane && viewport.z <= feed.farClipPlane
			&& viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
		PlaceMarker(point, viewport, inside);

		Color color = enemy ? enemyTint : Color.white;
		ring.color = color;
		centre.color = color;
		arrow.color = color;
		centre.rectTransform.localRotation = enemy ? Quaternion.Euler(0f, 0f, 45f) : Quaternion.identity;
		bool filled = enemy || (inside && !IsBlocked(viewport, point));
		if (centre.gameObject.activeSelf != filled) centre.gameObject.SetActive(filled);
		if (arrow.gameObject.activeSelf == inside) arrow.gameObject.SetActive(!inside);
		if (shownMetres != metres)
		{
			shownMetres = metres;
			distance.text = $"{metres} m";
		}
		if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
	}

	private void PlaceMarker(Vector3 point, Vector3 viewport, bool inside)
	{
		Rect rect = screen.rect;
		Vector2 offset = new((viewport.x - .5f) * rect.width, (viewport.y - .5f) * rect.height);
		Vector2 half = rect.size * .5f;
		float radius = ring.rectTransform.rect.width * .5f;
		float inset = radius + 6f;
		if (!inside)
		{
			Vector2 direction = EdgeDirection(point, viewport.z, offset);
			float arrowSize = arrow.rectTransform.rect.width;
			float reach = radius + arrowSize * .5f + 4f;
			inset = reach + arrowSize * .5f + 6f;
			offset = EdgeOffset(half - Vector2.one * inset, direction);
			arrow.rectTransform.anchoredPosition = direction * reach;
			arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
		}

		Vector2 limit = half - Vector2.one * inset;
		Vector2 pos = Vector2.Max(-limit, Vector2.Min(limit, offset));
		ring.rectTransform.anchoredPosition = pos;
		PlaceDistance(half, pos, radius);
	}

	private Vector2 EdgeDirection(Vector3 point, float depth, Vector2 offset)
	{
		if (depth > 0f && offset.sqrMagnitude > .001f) return offset.normalized;
		if (depth > 0f) return Vector2.up;

		Vector3 local = feed.transform.InverseTransformDirection(point - feed.transform.position);
		// Keep the previous side within about five degrees of directly behind the camera.
		if (Mathf.Abs(local.x) > -local.z * .0875f) rearSide = Mathf.Sign(local.x);
		return new Vector2(rearSide, 0f);
	}

	private static Vector2 EdgeOffset(Vector2 half, Vector2 direction)
	{
		float ratio = Mathf.Max(Mathf.Abs(direction.x) / half.x, Mathf.Abs(direction.y) / half.y);
		return direction / ratio;
	}

	private void PlaceDistance(Vector2 half, Vector2 pos, float radius)
	{
		RectTransform label = distance.rectTransform;
		float gap = radius + 8f;
		bool left = pos.x + gap + label.rect.width > half.x - 6f;
		distance.alignment = left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
		float limit = half.y - label.rect.height * .5f - 6f;
		float y = Mathf.Clamp(pos.y, -limit, limit);
		label.anchoredPosition = new Vector2((left ? -1f : 1f) * (gap + label.rect.width * .5f), y - pos.y);
	}

	private bool IsBlocked(Vector3 viewport, Vector3 point)
	{
		Ray ray = feed.ViewportPointToRay(viewport);
		// Leave the ground surface at the ping outside the visibility ray.
		float range = Vector3.Distance(ray.origin, point) - .05f;
		return range > 0f && feed.gameObject.scene.GetPhysicsScene().Raycast(ray.origin, ray.direction, range,
			blockers, QueryTriggerInteraction.Ignore);
	}

	private void Hide()
	{
		if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
	}
}
