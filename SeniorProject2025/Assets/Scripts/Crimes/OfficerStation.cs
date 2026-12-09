using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The officer desk in the city: a copy of the upgrade store's table, set up right next to it, with a
/// uniformed officer behind it instead of the shopkeeper. Walk up and press E to open the POLICE
/// OFFICERS screen (hire, duty, looks). It opens on top of the city, so it works online too.
///
/// Built when the city loads. To place it by hand instead, put an object with this component in the
/// scene (it needs a trigger collider) and no copy is made.
/// </summary>
public class OfficerStation : MonoBehaviour
{
    private const float Gap = 1.2f; // metres between the two tables

    private GameObject prompt;
    private bool inside;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => Make(scene);
        Make(SceneManager.GetActiveScene());
    }

    private static void Make(Scene scene)
    {
        if (scene.name != MultiplayerSession.GameScene || FindFirstObjectByType<OfficerStation>() != null)
            return;

        EnterUpgradeScene store = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (EnterUpgradeScene e in root.GetComponentsInChildren<EnterUpgradeScene>(true))
                if (e.gameScene != null && e.gameScene.Contains("Upgrade"))
                    store = e;
        if (store == null)
            return;

        GameObject src = store.gameObject;
        GameObject copy = Instantiate(src, src.transform.parent);
        copy.name = "OfficerStation";
        DestroyImmediate(copy.GetComponent<EnterUpgradeScene>());
        copy.transform.SetPositionAndRotation(Beside(src), src.transform.rotation);

        // Sign over the table
        foreach (TMP_Text t in copy.GetComponentsInChildren<TMP_Text>(true))
            if (t.text == store.nameOfUpgrade || t.gameObject.name == "GameNameText")
                t.text = "Police Officers";

        SwapKeeper(copy);
        copy.AddComponent<OfficerStation>();
    }

    // Next to the store, on whichever side is clear (right, left, behind, in front)
    private static Vector3 Beside(GameObject src)
    {
        Bounds b = new Bounds(src.transform.position, Vector3.one);
        bool any = false;
        foreach (Renderer r in src.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }

        Transform t = src.transform;
        Vector3[] sides = { t.right, -t.right, -t.forward, t.forward };
        foreach (Vector3 side in sides)
        {
            float width = Mathf.Abs(Vector3.Dot(b.size, new Vector3(Mathf.Abs(side.x), Mathf.Abs(side.y), Mathf.Abs(side.z))));
            Vector3 offset = side * (width + Gap);
            Vector3 centre = b.center + offset + Vector3.up * 0.35f; // clear of the pavement
            Vector3 half = new Vector3(b.extents.x * 0.9f, Mathf.Max(0.1f, b.extents.y - 0.4f), b.extents.z * 0.9f);
            bool blocked = false;
            foreach (Collider c in Physics.OverlapBox(centre, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(t) || c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic)
                    continue;
                blocked = true;
                break;
            }
            if (!blocked)
                return t.position + offset;
        }
        return t.position + t.right * (b.size.x + Gap);
    }

    // The shopkeeper becomes one of your officers
    private static void SwapKeeper(GameObject copy)
    {
        Animator keeper = null;
        foreach (Animator a in copy.GetComponentsInChildren<Animator>(true))
            if (a.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) { keeper = a; break; }
        if (keeper == null)
            return;
        var officer = new GameObject("DeskOfficer");
        officer.transform.SetParent(keeper.transform.parent, false);
        officer.transform.SetPositionAndRotation(keeper.transform.position, keeper.transform.rotation);
        if (OfficerPreview.BuildBody(officer.transform, keeper.gameObject.layer) == null)
        {
            Destroy(officer);
            return;
        }
        officer.AddComponent<OfficerLookApplier>().Apply(PoliceBots.PackLook(4, 0, 0));
        foreach (Renderer r in keeper.GetComponentsInChildren<Renderer>(true))
            r.enabled = false;
    }

    private void Start()
    {
        // "E to manage officers", styled by the HUD like every other prompt
        Canvas c = RuntimeUI.CreateOverlayCanvas("OfficerPromptCanvas", 12);
        c.transform.SetParent(transform, false);
        TextMeshProUGUI t = RuntimeUI.Text("Prompt", c.transform, "E to manage officers", 30, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(600f, 50f));
        prompt = t.gameObject;
        prompt.SetActive(false);
    }

    private void Update()
    {
        bool show = inside && !OfficersScreen.IsOpen && !OnlineOverlay.IsOpen && !LocalPlayer.IsInCar;
        if (prompt != null && prompt.activeSelf != show)
            prompt.SetActive(show);

        if (show && Input.GetKeyDown(KeyCode.E) && !ChatBox.BlocksKeys && !PauseMenu.IsPausedNow)
            OfficersScreen.Open();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            inside = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
            inside = false;
    }
}
