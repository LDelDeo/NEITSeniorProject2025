using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Phase 6: each player's look (skin, shirt, pants; see <see cref="OfficerLook"/>), gun camo and baton camo,
/// sent to everyone so teammates see them.
/// </summary>
public partial class NetworkPlayer
{
    public readonly NetworkVariable<int> Look = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<FixedString64Bytes> Camo = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public readonly NetworkVariable<FixedString64Bytes> BatonCamo = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public readonly NetworkVariable<int> ShieldColor = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private OfficerLookApplier lookApplier;
    private string appliedCamo;
    private string appliedBatonCamo;
    private int appliedShield = -1;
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
        SetIfChanged(ShieldColor, ShieldColors.Selected);
        string batonCamo = BatonCamos.Selected;
        if (BatonCamo.Value.ToString() != batonCamo)
            BatonCamo.Value = new FixedString64Bytes(batonCamo);
    }

    /// <summary>The baton was just repainted with its normal colours: put the camo back on.</summary>
    public void ResetBatonCamo() => appliedBatonCamo = null;

    // Everyone: put the look and camo on this player's officer
    private void UpdateLook()
    {
        if (lookApplier == null)
            lookApplier = gameObject.AddComponent<OfficerLookApplier>();
        lookApplier.Apply(Look.Value);

        string camo = Camo.Value.ToString();
        if (camo != appliedCamo && Combat != null && Combat.ApplyCamo(camo))
            appliedCamo = camo;

        string batonCamo = BatonCamo.Value.ToString();
        if (batonCamo != appliedBatonCamo && Combat != null && Combat.ApplyBatonCamo(batonCamo))
            appliedBatonCamo = batonCamo;

        if (shieldVisual != null && appliedShield != ShieldColor.Value)
        {
            ShieldColors.Apply(shieldVisual, ShieldColor.Value);
            appliedShield = ShieldColor.Value;
        }
    }
}
