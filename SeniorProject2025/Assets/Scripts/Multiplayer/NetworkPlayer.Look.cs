using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Phase 6: each player's look (skin, shirt, pants; see <see cref="OfficerLook"/>) and gun camo,
/// sent to everyone so teammates see them.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<int> Look = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<FixedString64Bytes> Camo = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private OfficerLookApplier lookApplier;
    private string appliedCamo;
    private float nextLookCheck;

    // Owner: what you picked (checked now and then; it only changes in menus and the camo shop)
    private void SyncOwnLook()
    {
        if (Time.time < nextLookCheck)
            return;
        nextLookCheck = Time.time + 1f;
        SetIfChanged(Look, OfficerLook.Packed);
        string camo = GameSave.GetString("SelectedCamo", "");
        if (Camo.Value.ToString() != camo)
            Camo.Value = new FixedString64Bytes(camo);
    }

    // Everyone: put the look and camo on this player's officer
    private void UpdateLook()
    {
        if (lookApplier == null)
            lookApplier = gameObject.AddComponent<OfficerLookApplier>();
        lookApplier.Apply(Look.Value);

        string camo = Camo.Value.ToString();
        if (camo != appliedCamo && Combat != null && Combat.ApplyCamo(camo))
            appliedCamo = camo;
    }
}
