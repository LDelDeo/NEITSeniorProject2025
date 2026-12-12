using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Online, a crime's money isn't paid straight into your account: your cut drops on the ground at
/// the scene as a pile of cash with your name on it, and whoever walks over it first gets it. So
/// grab yours quickly, or grab a teammate's while they're still reading their reward screen.
///
/// The host keeps the list (so two players can't both take the same pile) and tells everyone when
/// one appears or is taken. Piles stay until someone picks them up.
/// </summary>
public class CashBags : MonoBehaviour
{
    private const float PickupRadius = 1.8f;
    private const float PickupHeight = 2.5f;
    private const float ArmSeconds = 1.5f;      // nobody can grab it in the first moment
    private const float ClaimRetry = 1f;

    private class Pile
    {
        public int id;
        public Vector3 position;
        public int amount;
        public ulong owner;
        public float shownAt;
        public GameObject visual;
        public Transform spinner;
        public float claimSentAt = -100f;
    }

    private static CashBags instance;
    private readonly Dictionary<int, Pile> piles = new Dictionary<int, Pile>();

    // Host only: every pile still on the ground
    private static readonly Dictionary<int, (Vector3 position, int amount, ulong owner)> hostPiles =
        new Dictionary<int, (Vector3, int, ulong)>();
    private static int nextId = 1;

    /// <summary>Where the next payout should drop (the crime that just ended), if known.</summary>
    public static Vector3? NextDropPoint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        hostPiles.Clear();
        nextId = 1;
        NextDropPoint = null;
    }

    public static void Ensure()
    {
        if (instance != null)
            return;
        var go = new GameObject("CashBags");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<CashBags>();
    }

    // ---------------------------------------------------------------- Dropping

    /// <summary>Your crime cut: put it on the ground near <paramref name="near"/> (a little to one side, at random).</summary>
    public static void Drop(int amount, Vector3 near)
    {
        if (amount <= 0 || NetworkPlayer.Local == null)
            return;
        NetworkPlayer.Local.DropCashRpc(OpenSpot(near), amount);
    }

    // A spot out in the open a few metres from the scene: never inside a building or behind a wall
    // from it (a random offset used to put piles in the middle of buildings). If the scene point
    // itself is inside something, it starts from where you're standing instead.
    private static Vector3 OpenSpot(Vector3 near)
    {
        Vector3 from = OntoGround(near);
        Transform me = LocalPlayer.Transform;
        if (Blocked(from) && me != null && (me.position - near).sqrMagnitude < 60f * 60f)
            from = me.position;

        float start = Random.Range(0f, 360f);
        for (int i = 0; i < 12; i++)
        {
            float angle = (start + i * 30f) * Mathf.Deg2Rad;
            float dist = i < 6 ? Random.Range(2f, 4f) : Random.Range(1f, 2f);
            Vector3 spot = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
            if (Wall(from + Vector3.up, spot + Vector3.up))
                continue;
            Vector3 ground = OntoGround(spot);
            if (Mathf.Abs(ground.y - from.y) > 1.5f || Blocked(ground))
                continue;
            return ground;
        }
        return from;
    }

    // Is there something solid (not a car or a person) in the way between two points?
    private static bool Wall(Vector3 a, Vector3 b)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(a, b - a, Vector3.Distance(a, b), ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody == null && hit.collider.GetComponentInParent<CharacterController>() == null)
                return true;
        return false;
    }

    // Is a person-sized space standing on this spot inside something solid?
    private static bool Blocked(Vector3 ground)
    {
        foreach (Collider c in Physics.OverlapCapsule(ground + Vector3.up * 0.5f, ground + Vector3.up * 1.6f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
            if (c.attachedRigidbody == null && c.GetComponentInParent<CharacterController>() == null)
                return true;
        return false;
    }

    // Down onto the real ground: skips cars, people and anything else that moves (they have a
    // Rigidbody), which used to leave piles floating where a car or NPC had been
    private static Vector3 OntoGround(Vector3 spot)
    {
        RaycastHit[] hits = Physics.RaycastAll(spot + Vector3.up * 2f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 ground = spot;
        foreach (RaycastHit hit in hits)
        {
            if (hit.rigidbody != null || hit.collider.GetComponentInParent<CharacterController>() != null)
                continue;
            if (hit.distance < best)
            {
                best = hit.distance;
                ground = hit.point;
            }
        }
        return ground;
    }

    /// <summary>Where your cut goes: the crime that just ended, or where you're standing.</summary>
    public static Vector3 TakeDropPoint(GameObject crime)
    {
        Vector3 point = crime != null ? crime.transform.position
            : NextDropPoint ?? (LocalPlayer.Transform != null ? LocalPlayer.Transform.position : Vector3.zero);
        NextDropPoint = null;
        return point;
    }

    public static void HostDrop(Vector3 position, int amount, ulong owner)
    {
        if (amount <= 0 || NetworkPlayer.Local == null)
            return;
        int id = nextId++;
        hostPiles[id] = (position, amount, owner);
        NetworkPlayer.Local.CashDroppedRpc(id, position, amount, owner);
    }

    /// <summary>Host: tell a player who just arrived about every pile on the ground.</summary>
    public static void HostSendAll()
    {
        if (NetworkPlayer.Local == null)
            return;
        foreach (var kv in hostPiles)
            NetworkPlayer.Local.CashDroppedRpc(kv.Key, kv.Value.position, kv.Value.amount, kv.Value.owner);
    }

    public static void OnDropped(int id, Vector3 position, int amount, ulong owner)
    {
        Ensure();
        if (instance.piles.ContainsKey(id))
            return;
        var pile = new Pile { id = id, position = position, amount = amount, owner = owner, shownAt = Time.time };
        instance.BuildVisual(pile);
        instance.piles[id] = pile;
    }

    // ---------------------------------------------------------------- Taking

    public static void HostClaim(int id, ulong taker)
    {
        if (!hostPiles.TryGetValue(id, out var pile) || NetworkPlayer.Local == null)
            return; // someone was faster
        hostPiles.Remove(id);
        NetworkPlayer.Local.CashTakenRpc(id, taker, pile.owner, pile.amount);
    }

    private AudioSource pickupAudio;

    // The shop's purchase "ka-ching" when you pick up cash (any pile, yours or a teammate's)
    private void PlayPickupSound()
    {
        AudioClip clip = MultiplayerUIStyle.Current.cashPickupSound;
        if (clip == null)
            return;
        if (pickupAudio == null)
        {
            pickupAudio = gameObject.AddComponent<AudioSource>();
            pickupAudio.playOnAwake = false;
            pickupAudio.spatialBlend = 0f; // 2D: always heard the same
        }
        pickupAudio.PlayOneShot(clip);
    }

    public static void OnTaken(int id, ulong taker, ulong owner, int amount)
    {
        Ensure();
        if (instance.piles.TryGetValue(id, out Pile pile))
        {
            if (pile.visual != null)
                Destroy(pile.visual);
            instance.piles.Remove(id);
        }

        ulong me = NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerClientId : ulong.MaxValue;
        string takerName = NameOf(taker);
        string ownerName = NameOf(owner);
        string money = "$" + amount.ToString("N0");

        if (taker == me)
        {
            if (LocalPlayer.Data != null)
                LocalPlayer.Data.AddCredits(amount);
            instance.PlayPickupSound();
            MultiplayerToast.Show(owner == me ? "Collected your cut: +" + money
                : "You grabbed " + ownerName + "'s cut: +" + money);
        }
        else if (owner == me)
            MultiplayerToast.Show(takerName + " stole your cut! (" + money + ")");
        else if (owner != taker)
            MultiplayerToast.Show(takerName + " grabbed " + ownerName + "'s cut (" + money + ")");
    }

    private static string NameOf(ulong id)
    {
        NetworkPlayer p = NetworkPlayer.ByClientId(id);
        return p != null ? p.DisplayName : "Someone";
    }

    void Update()
    {
        if (!MultiplayerSession.IsOnline)
        {
            foreach (Pile p in piles.Values)
                if (p.visual != null)
                    Destroy(p.visual);
            piles.Clear();
            hostPiles.Clear();
            return;
        }

        float spin = 90f * Time.deltaTime;
        Transform me = LocalPlayer.Transform;
        PlayerStats stats = LocalPlayer.Stats;
        bool canPick = me != null && NetworkPlayer.Local != null && !OnlineOverlay.IsOpen
                       && (stats == null || !stats.isRespawning);

        foreach (Pile p in piles.Values)
        {
            if (p.spinner != null)
            {
                p.spinner.Rotate(0f, spin, 0f, Space.World);
                p.spinner.localPosition = new Vector3(0f, 0.55f + Mathf.Sin(Time.time * 2.5f + p.id) * 0.08f, 0f);
            }

            if (!canPick || Time.time - p.shownAt < ArmSeconds || Time.time - p.claimSentAt < ClaimRetry)
                continue;
            Vector3 d = me.position - p.position;
            if (d.x * d.x + d.z * d.z <= PickupRadius * PickupRadius && Mathf.Abs(d.y) <= PickupHeight)
            {
                p.claimSentAt = Time.time;
                NetworkPlayer.Local.ClaimCashRpc(p.id);
            }
        }
    }

    // A spinning green "$" with a soft glow and the owner's name and amount over it
    private void BuildVisual(Pile pile)
    {
        var root = new GameObject("Cash " + pile.id);
        root.transform.position = pile.position;
        pile.visual = root;

        var spinner = new GameObject("Dollar").transform;
        spinner.SetParent(root.transform, false);
        pile.spinner = spinner;
        TextMeshPro sign = MakeText(spinner, "$", 9f, new Color(0.35f, 1f, 0.4f));
        sign.outlineWidth = 0.25f;
        // A second, mirrored copy so it reads from behind as it turns
        TextMeshPro back = MakeText(spinner, "$", 9f, new Color(0.35f, 1f, 0.4f));
        back.outlineWidth = 0.25f;
        back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        var glow = new GameObject("Glow");
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = Vector3.up * 0.6f;
        Light light = glow.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.4f, 1f, 0.45f);
        light.range = 3.5f;
        light.intensity = 2f;

        var label = new GameObject("Label").transform;
        label.SetParent(root.transform, false);
        label.localPosition = Vector3.up * 1.35f;
        NetworkPlayer owner = NetworkPlayer.ByClientId(pile.owner);
        string who = owner != null ? (owner.IsOwner ? "Your cut" : owner.DisplayName + "'s cut") : "Cash";
        TextMeshPro text = MakeText(label, who + "  <color=#8CFF8C>$" + pile.amount.ToString("N0") + "</color>", 2f, Color.white);
        text.fontStyle = FontStyles.Bold;
        label.gameObject.AddComponent<FaceCamera>();
    }

    private static TextMeshPro MakeText(Transform parent, string s, float size, Color color)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        TextMeshPro t = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            t.font = font;
        t.text = s;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        t.rectTransform.sizeDelta = new Vector2(4f, 1f);
        t.outlineWidth = 0.15f;
        t.outlineColor = new Color32(0, 0, 0, 180);
        return t;
    }

    /// <summary>Keeps a label turned to the camera.</summary>
    private class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null)
                transform.rotation = cam.transform.rotation;
        }
    }
}
