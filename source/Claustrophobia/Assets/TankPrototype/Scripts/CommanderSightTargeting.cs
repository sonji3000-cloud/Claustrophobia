using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
public sealed class CommanderSightTargeting : MonoBehaviour
{
	[SerializeField] private Image aim;
	[SerializeField] private Image ring;
	[SerializeField] private Image marker;
	[SerializeField, Min(0f)] private float markerHeight = .8f;
	[SerializeField] private LayerMask sightMask = Physics.DefaultRaycastLayers;
	[SerializeField, Min(.05f)] private float holdSeconds = .4f;
	[SerializeField, Min(0f)] private float confirmSeconds = .5f;
	[SerializeField] private Color holdTint = new(1f, .83f, .47f);
	[SerializeField] private Color confirmTint = new(.61f, .9f, .78f);

	private RectTransform aimRect;
	private RectTransform canvasRect;
	private TankTarget target;
	private uint version;
	private float startedAt;
	private float confirmUntil;

	private void Awake()
	{
		aimRect = (RectTransform)transform;
		canvasRect = aimRect.parent as RectTransform;
	}

	internal void Read(Camera camera, Vector2 point, bool pressed, bool held, CommanderMapView map)
	{
		ReadHold(camera, point, pressed, held, map);
		if (marker != null)
			marker.enabled = map != null && map.TryGetTargetPing(out TankTarget marked) && TryPlaceMarker(camera, marked);
	}

	private void ReadHold(Camera camera, Vector2 point, bool pressed, bool held, CommanderMapView map)
	{
		if (aim == null || ring == null || canvasRect == null) return;

		Vector2 local = default;
		bool inView = camera.pixelRect.Contains(point) &&
			RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, point, null, out local);
		aim.enabled = inView;
		if (!inView)
		{
			ResetHold();
			return;
		}

		aimRect.anchoredPosition = local - canvasRect.rect.center;
		float now = Time.unscaledTime;
		if (pressed)
		{
			confirmUntil = 0f;
			ring.fillAmount = 0f;
			target = held ? FindEnemy(camera, point) : null;
			if (target == null) return;

			version = target.Version;
			startedAt = now;
			ring.color = holdTint;
			return;
		}

		if (target == null)
		{
			if (now >= confirmUntil) ring.fillAmount = 0f;
			return;
		}

		if (!held || target.Version != version || FindEnemy(camera, point) != target)
		{
			ResetHold();
			return;
		}

		ring.fillAmount = Mathf.Clamp01((now - startedAt) / holdSeconds);
		if (ring.fillAmount < 1f) return;

		if (map != null && map.IsBound && !map.TrySetTargetPing(target))
		{
			ResetHold();
			return;
		}

		ring.color = confirmTint;
		confirmUntil = now + confirmSeconds;
#if UNITY_EDITOR
		Debug.Log($"[Commander sight] Confirmed {target.name}.", target);
#endif
		target = null;
	}

	private TankTarget FindEnemy(Camera camera, Vector2 point)
	{
		Ray ray = camera.ScreenPointToRay(point);
		float range = camera.farClipPlane - camera.nearClipPlane;
		if (!TryHit(camera, ray, range, out RaycastHit hit)) return null;

		return TankTarget.TryResolve(hit.collider, out TankTarget enemy) && enemy.IsEnemy && enemy.CanTarget
			? enemy : null;
	}

	private bool TryPlaceMarker(Camera camera, TankTarget marked)
	{
		Vector3 point = marked.AimPoint.position;
		Vector3 aimScreen = camera.WorldToScreenPoint(point);
		if (aimScreen.z < camera.nearClipPlane || aimScreen.z > camera.farClipPlane) return false;

		Vector3 screen = camera.WorldToScreenPoint(point + Vector3.up * markerHeight);
		if (screen.z < camera.nearClipPlane || screen.z > camera.farClipPlane || !camera.pixelRect.Contains(screen))
			return false;

		Ray ray = camera.ScreenPointToRay(aimScreen);
		float range = Vector3.Distance(ray.origin, point);
		if (TryHit(camera, ray, range, out RaycastHit hit) && !hit.collider.transform.IsChildOf(marked.transform))
			return false;

		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(aimRect, screen, null, out Vector2 local))
			return false;

		marker.rectTransform.anchoredPosition = local;
		return true;
	}

	private bool TryHit(Camera camera, Ray ray, float range, out RaycastHit hit)
	{
		PhysicsScene world = camera.gameObject.scene.GetPhysicsScene();
		return world.Raycast(ray.origin, ray.direction, out hit, range, sightMask & camera.cullingMask,
			QueryTriggerInteraction.Ignore);
	}

	private void OnDisable()
	{
		ResetHold();
		if (marker != null) marker.enabled = false;
	}

	private void ResetHold()
	{
		target = null;
		confirmUntil = 0f;
		if (ring != null) ring.fillAmount = 0f;
	}
}
