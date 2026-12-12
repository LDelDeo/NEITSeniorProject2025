using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections.Generic;

public class CamoShopUI : MonoBehaviour
{
    [Header("Camo Settings")]
    public Material[] purchaseableCamoMaterials;
    public GameObject camoItemPrefab;
    public Transform camoListContainer;
    public int[] camoPrices;
    public int[] camoRequiredLevels;

    [Header("UI Elements")]
    public TMP_Text creditsAMT;
    public TMP_Text levelAMT;

    [Header("Script Grabs")]
    public PlayerData playerData;

    [Header("Showcase Gun")]
    public List<MeshRenderer> showcaseGunRenderers;

    [Header("Purchase Animation")]
    public TMP_Text animationText;
    public Animator purchaseAnim;

    private Material currentSelectedCamo;
    private int playerLevel;
    private TechShop shop;

    // One camo for both weapons, like the original shop: it goes on the pistol and the baton
    private const string PurchasedPrefix = "Camo_Purchased_";
    private const string SelectedKey = "SelectedCamo";

    private static readonly Color CamoColor = new Color(0.35f, 0.90f, 0.45f);

    private void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        BuildShop();
    }

    // The list, buttons and labels are built in code (TechShop); the scene's old canvas is hidden
    private void BuildShop()
    {
        SetShowcase();
        TechShop.HideCanvasOf(creditsAMT);

        if (purchaseableCamoMaterials == null || purchaseableCamoMaterials.Length == 0)
            return;

        string firstCamoKey = PurchasedPrefix + purchaseableCamoMaterials[0].name;
        if (!GameSave.HasKey(firstCamoKey))
            GameSave.SetInt(firstCamoKey, 1);
        if (!GameSave.HasKey(SelectedKey))
            GameSave.SetString(SelectedKey, purchaseableCamoMaterials[0].name);

        playerLevel = GameSave.GetInt("Level", 1);

        var items = new List<TechShop.Item>();
        for (int i = 0; i < purchaseableCamoMaterials.Length; i++)
        {
            Material camo = purchaseableCamoMaterials[i];
            if (camo == null)
                continue;
            int requiredLevel = camoRequiredLevels != null && camoRequiredLevels.Length > i ? camoRequiredLevels[i] : 1;
            string camoKey = PurchasedPrefix + camo.name;

            items.Add(new TechShop.Item
            {
                name = camo.name.Replace('_', ' '),
                caption = i == 0 ? "Standard issue" : requiredLevel > 1 ? "Level " + requiredLevel + " camo" : "Pistol and baton",
                price = camoPrices != null && camoPrices.Length > i ? camoPrices[i] : 100,
                isOwned = () => GameSave.GetInt(camoKey, 0) == 1,
                isEquipped = () => GameSave.GetString(SelectedKey, "") == camo.name,
                lockReason = () => playerLevel >= requiredLevel ? null : "Reach level " + requiredLevel,
                unlockProgress = () => playerLevel / (float)Mathf.Max(1, requiredLevel),
                onBought = () =>
                {
                    GameSave.SetInt(camoKey, 1);
                    SteamAchievementsManager.Unlock("paintWeapon");
                },
                onEquip = () =>
                {
                    GameSave.SetString(SelectedKey, camo.name);
                    currentSelectedCamo = camo;
                    ApplyCamoToGun(camo);
                },
                onPreview = () => ApplyCamoToGun(camo),
            });
        }

        string selected = GameSave.GetString(SelectedKey, "");
        currentSelectedCamo = System.Array.Find(purchaseableCamoMaterials, m => m != null && m.name == selected);
        if (currentSelectedCamo == null)
            currentSelectedCamo = purchaseableCamoMaterials[0];
        ApplyCamoToGun(currentSelectedCamo);

        shop = TechShop.Create(gameObject, "ARMORY", "WEAPON CAMO", CamoColor,
            () => playerData.credits, amount => playerData.SpendCredits(amount), ExitCamoShop,
            () => "LEVEL " + playerLevel);
        shop.AddTab("CAMOS", "One finish for your pistol and baton.", CamoColor, items, () => ShowShield(false));
        shop.AddTab("SHIELDS", "The glow of your riot shield. Teammates see it too.", ShieldColor, ShieldItems(), () => ShowShield(true));
    }

    private static readonly Color ShieldColor = new Color(0.35f, 0.65f, 1f);

    // The SHIELDS tab swaps the pistol and baton on the pedestal for a demo riot shield wearing the colour
    private GameObject demoShield;

    private void OnDestroy()
    {
        if (demoShield != null)
            Destroy(demoShield);
    }

    private void ShowShield(bool on)
    {
        if (on && demoShield == null)
            BuildDemoShield();
        if (demoShield != null)
        {
            demoShield.SetActive(on);
            if (on) ShieldColors.Apply(demoShield, ShieldColors.Selected);
        }
        bool weapons = !on || demoShield == null;
        if (showcaseGunRenderers != null)
            foreach (MeshRenderer r in showcaseGunRenderers)
                if (r != null) r.enabled = weapons;
        if (showcaseBaton != null)
            showcaseBaton.SetActive(weapons);
    }

    private void BuildDemoShield()
    {
        GameObject prefab = Resources.Load<GameObject>("ShieldDemo");
        if (prefab == null || !gunMeasured)
            return;
        var holder = new GameObject("ShieldHolder");
        holder.SetActive(false);
        GameObject copy = Instantiate(prefab, holder.transform);
        foreach (Animator a in copy.GetComponentsInChildren<Animator>(true)) DestroyImmediate(a); // its open/close animation would shrink it away
        copy.transform.SetParent(null, false);
        Destroy(holder);
        copy.name = "DemoShield";
        // In the armory's own scene: opened on top of the city it landed in the city scene, so it stayed
        // behind after you left and showed up on the next visit (camo tab) and in the garage
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copy, gameObject.scene);
        int layer = showcaseGunRenderers != null && showcaseGunRenderers.Count > 0 && showcaseGunRenderers[0] != null ? showcaseGunRenderers[0].gameObject.layer : 0;
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = true;

        // Stood up where the gun is, as tall as the pistol and baton together, facing the camera
        float tall = Mathf.Max(gunBounds.size.x, gunBounds.size.y, gunBounds.size.z) * 1.5f;
        copy.transform.localScale = new Vector3(tall * 0.75f, tall, 1f);
        copy.transform.position = gunBounds.center;
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 toCam = cam.transform.position - gunBounds.center;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.0001f)
                copy.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up); // a quad shows its face along -forward
        }
        copy.SetActive(true);
        demoShield = copy;
    }

    private List<TechShop.Item> ShieldItems()
    {
        var items = new List<TechShop.Item>();
        for (int i = 0; i < ShieldColors.Count; i++)
        {
            int index = i;
            int requiredLevel = ShieldColors.RequiredLevels[i];
            string key = ShieldColors.PurchasedPrefix + ShieldColors.Names[i];
            items.Add(new TechShop.Item
            {
                name = ShieldColors.Names[i],
                caption = i == 0 ? "Standard issue" : requiredLevel > 1 ? "Level " + requiredLevel + " shield" : "Riot shield",
                swatch = ShieldColors.Swatch(i),
                price = ShieldColors.Prices[i],
                isOwned = () => ShieldColors.Owned(index),
                isEquipped = () => ShieldColors.Selected == index,
                lockReason = () => playerLevel >= requiredLevel ? null : "Reach level " + requiredLevel,
                unlockProgress = () => playerLevel / (float)Mathf.Max(1, requiredLevel),
                onBought = () => GameSave.SetInt(key, 1),
                onEquip = () => { GameSave.SetInt(ShieldColors.SelectedKey, index); ShieldColors.Apply(demoShield, index); },
                onPreview = () => ShieldColors.Apply(demoShield, index),
            });
        }
        return items;
    }

    // ---------------------------------------------------------------- Showcase: pistol and baton

    private GameObject showcaseBaton;
    private Material batonDefault;
    private Bounds gunBounds;
    private bool gunMeasured;

    // The showcase shows the pistol with the baton under it, both wearing the camo
    private void SetShowcase()
    {
        if (!gunMeasured)
            MeasureGun();
        // The armory scene already stands its own baton next to the gun (it's in the camo list);
        // a second copy came out giant under the pedestal
        if (showcaseBaton == null && !SceneHasBaton())
            BuildShowcaseBaton();
    }

    private bool SceneHasBaton()
    {
        if (showcaseGunRenderers != null)
            foreach (MeshRenderer r in showcaseGunRenderers)
                if (r != null && r.name.IndexOf("baton", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
        return false;
    }

    private void MeasureGun()
    {
        gunMeasured = true;
        bool any = false;
        if (showcaseGunRenderers != null)
            foreach (MeshRenderer r in showcaseGunRenderers)
            {
                if (r == null) continue;
                if (!any) { gunBounds = r.bounds; any = true; }
                else gunBounds.Encapsulate(r.bounds);
            }
    }

    private void BuildShowcaseBaton()
    {
        GameObject prefab = Resources.Load<GameObject>("Multiplayer/NetworkPlayer");
        NetworkPlayerCombat combat = prefab != null ? prefab.GetComponentInChildren<NetworkPlayerCombat>(true) : null;
        if (combat == null || combat.BatonModel == null || showcaseGunRenderers == null || showcaseGunRenderers.Count == 0 || showcaseGunRenderers[0] == null)
            return;

        // Copy it while switched off, so none of its scripts run
        var holder = new GameObject("BatonHolder");
        holder.SetActive(false);
        GameObject copy = Instantiate(combat.BatonModel, holder.transform);
        foreach (MonoBehaviour b in copy.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(b);
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);

        // Turns with the showcase gun, centred where the gun is
        Transform gun = showcaseGunRenderers[0].transform;
        ShowcaseSpinner spinner = gun.GetComponentInParent<ShowcaseSpinner>();
        var pivot = new GameObject("ShowcaseBaton");
        pivot.transform.SetParent(spinner != null ? spinner.transform : gun.parent, true);
        pivot.transform.position = gunBounds.center;
        pivot.transform.rotation = spinner != null ? spinner.transform.rotation : gun.rotation;

        copy.transform.SetParent(pivot.transform, false);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        copy.SetActive(true);
        Destroy(holder);
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = gun.gameObject.layer;

        // Lie it down the gun's long way, as long as the gun, just under it
        Bounds bb = Measure(copy);
        Vector3 size = bb.size;
        Vector3 gunSize = gunBounds.size;
        Vector3 batonLong = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
        Vector3 gunLong = gunSize.x >= gunSize.z ? Vector3.right : Vector3.forward;
        copy.transform.rotation = Quaternion.FromToRotation(batonLong, gunLong) * copy.transform.rotation; // both are world axes
        bb = Measure(copy);
        float longest = Mathf.Max(bb.size.x, bb.size.y, bb.size.z);
        float want = Mathf.Max(gunSize.x, gunSize.y, gunSize.z) * 1.15f;
        if (longest > 0.0001f)
            copy.transform.localScale *= want / longest;
        bb = Measure(copy);
        float gap = Mathf.Max(gunSize.y * 0.6f, bb.size.y * 0.5f) + bb.size.y * 0.5f + gunSize.y * 0.15f;
        copy.transform.position += gunBounds.center - Vector3.up * gap - bb.center;

        showcaseBaton = pivot;
        Renderer first = copy.GetComponentInChildren<MeshRenderer>(true);
        if (first != null && first.sharedMaterial != null)
            batonDefault = new Material(first.sharedMaterial) { color = new Color(0.12f, 0.12f, 0.13f) };
    }

    private static Bounds Measure(GameObject go)
    {
        // From the meshes themselves: a renderer that was only just switched on can still report
        // empty bounds, which stood the baton on end instead of laying it under the gun
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (MeshFilter f in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null) continue;
            Bounds local = f.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 w = f.transform.TransformPoint(corner);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; }
                else b.Encapsulate(w);
            }
        }
        if (!any)
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
        return b;
    }

    private void ApplyCamoToGun(Material camoMaterial)
    {
        if (showcaseGunRenderers != null)
        {
            foreach (var renderer in showcaseGunRenderers)
            {
                if (renderer != null)
                    renderer.material = camoMaterial;
            }
        }
        if (showcaseBaton != null)
        {
            // The first, free camo is the baton's own look
            Material m = camoMaterial == purchaseableCamoMaterials[0] && batonDefault != null ? batonDefault : camoMaterial;
            foreach (MeshRenderer r in showcaseBaton.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }
    }


    public void ExitCamoShop()
    {
        //SceneManager.LoadScene("MainScene");
        LoadingScreenManager.Load("MainScene");
    }
}
