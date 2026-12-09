using Unity.Netcode;
using UnityEngine;

/// <summary>Host -> teammates: the city's pedestrians and traffic (see <see cref="AmbientSync"/>).</summary>
public partial class NetworkPlayer
{
    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    public void AmbientPedsRpc(byte[] indices, Vector3[] positions, float[] yaws)
    {
        AmbientSync.ReceivePeds(indices, positions, yaws);
    }

    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    public void AmbientCarsRpc(int[] ids, byte[] models, sbyte[] paints, Vector3[] positions, float[] yaws)
    {
        AmbientSync.ReceiveCars(ids, models, paints, positions, yaws);
    }

    // Anyone -> everyone else: a pedestrian died (shot, run over)
    [Rpc(SendTo.NotMe)]
    public void PedestrianDiedRpc(int index)
    {
        AmbientSync.ReceiveDeath(index);
    }
}
