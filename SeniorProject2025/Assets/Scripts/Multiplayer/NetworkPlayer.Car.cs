using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Shared cop cars (Phase 4). Each player drives their own car on their own machine, as in single
/// player. Its model, paint, lights and position are sent to everyone, and every other machine shows
/// a copy of it (see <see cref="RemoteCar"/>): parked or being driven.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<FixedString64Bytes> CarModel = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<FixedString64Bytes> CarPaintCode = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<Vector3> CarPosition = new NetworkVariable<Vector3>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<Quaternion> CarRotation = new NetworkVariable<Quaternion>(
        Quaternion.identity, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> CarLightsOn = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<bool> HasCar = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Small moves of a parked car (physics settling) aren't worth sending
    private const float CarMoveDeadband = 0.02f;
    private const float CarTurnDeadband = 0.5f;

    private RemoteCar remoteCar;
    private float nextCarModelCheck;

    // ---------------------------------------------------------------- Owner

    private void SyncOwnCar()
    {
        EnterCarScript enter = LocalPlayer.Car;
        GameObject car = enter != null ? enter.car : null;
        SetIfChanged(HasCar, car != null);
        if (car == null)
            return;

        Transform t = car.transform;
        if ((t.position - CarPosition.Value).sqrMagnitude > CarMoveDeadband * CarMoveDeadband)
            CarPosition.Value = t.position;
        if (Quaternion.Angle(t.rotation, CarRotation.Value) > CarTurnDeadband)
            CarRotation.Value = t.rotation;
        if (enter.carLights != null)
            SetIfChanged(CarLightsOn, enter.carLights.activeSelf);

        // Model and paint only change in the car shop, so check now and then
        if (Time.time >= nextCarModelCheck)
        {
            nextCarModelCheck = Time.time + 1f;
            string model = GameSave.GetString("SelectedCar", "");
            if (CarModel.Value.ToString() != model)
                CarModel.Value = new FixedString64Bytes(model);
            string paint = CarPaint.GetPaint(model) ?? "";
            if (CarPaintCode.Value.ToString() != paint)
                CarPaintCode.Value = new FixedString64Bytes(paint);
        }
    }

    // ---------------------------------------------------------------- Everyone else

    private void UpdateRemoteCar()
    {
        bool show = HasCar.Value && InCity.Value && LocalPlayer.Transform != null && !OnlineOverlay.IsOpen;
        if (!show)
        {
            if (remoteCar != null)
                remoteCar.gameObject.SetActive(false);
            return;
        }

        if (remoteCar == null)
        {
            remoteCar = RemoteCar.Create(this);
            if (remoteCar == null)
                return; // our own car isn't loaded yet; try again next frame
            remoteCar.SnapTo(CarPosition.Value, CarRotation.Value);
        }
        if (!remoteCar.gameObject.activeSelf)
        {
            remoteCar.gameObject.SetActive(true);
            remoteCar.SnapTo(CarPosition.Value, CarRotation.Value);
        }

        remoteCar.Show(DisplayName, CarModel.Value.ToString(), CarPaintCode.Value.ToString(), CarLightsOn.Value);
        remoteCar.MoveTowards(CarPosition.Value, CarRotation.Value);
    }

    private void DestroyRemoteCar()
    {
        if (remoteCar != null)
            Destroy(remoteCar.gameObject);
        remoteCar = null;
    }
}
