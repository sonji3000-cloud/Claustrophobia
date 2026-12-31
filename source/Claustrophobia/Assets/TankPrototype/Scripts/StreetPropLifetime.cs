using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class StreetPropLifetime : MonoBehaviour
{
	[SerializeField] private CarentanDrive drive;
	[SerializeField] private Collider[] colliders;
	[SerializeField, Min(0f)] private float passAfter = 1f;
	[SerializeField, Min(0f)] private float removeAfter = 5f;

	private TickTimer removal;
	private bool passThrough;

	internal void StartTimer(Rigidbody tank, NetworkRunner runner)
	{
		if (removal.IsRunning || !isActiveAndEnabled || drive == null) return;

		if (tank == null || !tank.TryGetComponent(out TankMotor motor) || tank.isKinematic) return;

		removal = TickTimer.CreateFromSeconds(runner, Mathf.Max(passAfter, removeAfter));
		drive.RegisterTank(motor.gameObject);
		Invoke(nameof(OpenToTanks), passAfter);
	}

	internal bool ShouldRemove(NetworkRunner runner) => removal.Expired(runner);

	private void OpenToTanks()
	{
		passThrough = true;
		drive.OpenProp(this);
	}

	internal void IgnoreTank(Collider tank)
	{
		if (tank == null || !tank.enabled || !tank.gameObject.activeInHierarchy) return;

		foreach (Collider collider in colliders)
			if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
				Physics.IgnoreCollision(collider, tank);
	}

	internal void RefreshTankContacts()
	{
		if (passThrough && drive != null) drive.OpenProp(this);
	}

	private void OnDestroy()
	{
		if (passThrough && drive != null) drive.ForgetProp(this);
	}
}
