using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Store screenshots with people in them, rendered straight from the city with no HUD: officers
/// posed with the co-op officer model and its own animations, cop cars copied from the player's car
/// with the light bar on, and the real crime prefabs (robbers, dealers, fighters) posed too. The
/// scene is opened, dressed and rendered, never saved.
///   Unity -batchmode -quit -executeMethod StagedShots.Batch   (env STAGED_ONLY="1,3" for some)
/// Pictures go to Logs/Staged/shot{n}.png at 3840x2160.
/// </summary>
public static class StagedShots
{
    private const string MainScene = "Assets/Scenes/OpenWorldScene/MainScene/MainScene.unity";
    private static int width = 3840, height = 2160;

    private static readonly List<GameObject> staged = new List<GameObject>();
    private static readonly List<(GameObject go, AnimationClip clip, float t)> poses = new List<(GameObject, AnimationClip, float)>();
    private static Dictionary<string, AnimationClip> officerClips;
    private static EnterCarScript playerCar;
    private static CrimeSpawner spawner;
    private static LightingManager lighting;
    private static StringBuilder log;

    public static void Batch()
    {
        EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            c.enabled = false;
        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.renderMode != RenderMode.WorldSpace) c.enabled = false;
        playerCar = Object.FindFirstObjectByType<EnterCarScript>(FindObjectsInactive.Include);
        spawner = Object.FindFirstObjectByType<CrimeSpawner>(FindObjectsInactive.Include);
        lighting = Object.FindFirstObjectByType<LightingManager>(FindObjectsInactive.Include);
        // The player's own car stays parked at the start: hide it so it isn't in the shots
        if (playerCar != null && playerCar.car != null) playerCar.car.SetActive(false);
        Physics.SyncTransforms();

        string res = System.Environment.GetEnvironmentVariable("STAGED_RES");
        if (!string.IsNullOrEmpty(res)) { string[] r = res.Split('x'); width = int.Parse(r[0]); height = int.Parse(r[1]); }
        var only = new HashSet<int>();
        string o = System.Environment.GetEnvironmentVariable("STAGED_ONLY");
        if (!string.IsNullOrEmpty(o)) foreach (string s in o.Split(',')) only.Add(int.Parse(s));

        System.IO.Directory.CreateDirectory("Logs/Staged");
        if (System.Environment.GetEnvironmentVariable("STAGED_SCOUT2") == "1")
        {
            var sb2 = new StringBuilder();
            for (int d = 0; d < Districts.Count; d++)
            {
                Bounds b = Districts.BoundsOf(d);
                sb2.AppendLine($"district {Districts.Names[d]} {b.center} size {b.size}");
                foreach (Bounds pb in Districts.PartsOf(d)) sb2.AppendLine($"   part {pb.center} {pb.size}");
                var go = new GameObject("ScoutCam");
                Camera cam = go.AddComponent<Camera>();
                cam.orthographic = true; cam.orthographicSize = Mathf.Max(b.size.x * 9f / 16f, b.size.z) * 0.55f;
                go.transform.SetPositionAndRotation(new Vector3(b.center.x, 250f, b.center.z), Quaternion.Euler(90f, 0f, 0f));
                cam.farClipPlane = 600f;
                var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; SetTime(0.5f); cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                System.IO.File.WriteAllBytes($"Logs/Staged/district_{d}.png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            }
            sb2.AppendLine("station " + PoliceDispatch.StationPosition());
            var kinds2 = new (string, GameObject[])[] { ("graffiti", spawner.graffitiLocations), ("parking", spawner.illegalParkedCarLocations), ("drug", spawner.drugDealLocations), ("fight", spawner.streetFightLocations), ("rob", spawner.armedRobberyLocations), ("vandal", spawner.vandalismLocations), ("bomb", spawner.bombPlantLocations) };
            foreach (var (k, locs) in kinds2)
                for (int i = 0; i < locs.Length; i++)
                    if (locs[i] != null) sb2.AppendLine($"{k}{i} {locs[i].transform.position} {Districts.Names[Districts.Of(locs[i].transform.position)]}");
            System.IO.File.WriteAllText("Logs/Staged/scout2.txt", sb2.ToString());
            return;
        }
        if (System.Environment.GetEnvironmentVariable("STAGED_SCOUT") == "1")
        {
            var kinds = new (string, GameObject[])[] { ("drug", spawner.drugDealLocations), ("fight", spawner.streetFightLocations), ("rob", spawner.armedRobberyLocations), ("vandal", spawner.vandalismLocations) };
            var sbs = new StringBuilder();
            foreach (var (k, locs) in kinds)
                for (int i = 0; i < locs.Length; i++)
                {
                    Vector3 c = locs[i].transform.position;
                    var go = new GameObject("ScoutCam");
                    Camera cam = go.AddComponent<Camera>();
                    cam.orthographic = true; cam.orthographicSize = 35f;
                    go.transform.SetPositionAndRotation(c + Vector3.up * 120f, Quaternion.Euler(90f, 0f, 0f));
                    cam.farClipPlane = 300f;
                    var rt = new RenderTexture(500, 500, 24); cam.targetTexture = rt; cam.Render();
                    RenderTexture.active = rt;
                    var tex = new Texture2D(500, 500, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 500, 500), 0, 0);
                    System.IO.File.WriteAllBytes($"Logs/Staged/scout_{k}{i}.png", tex.EncodeToPNG());
                    RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
                    sbs.AppendLine($"{k}{i} {c}");
                }
            System.IO.File.WriteAllText("Logs/Staged/scout.txt", sbs.ToString());
            return;
        }
        log = new StringBuilder();
        var shots = new System.Action<int>[] { Shot0, Shot1, Shot2, Shot3, Shot4, Shot5, Shot6, Shot7, Shot8, Shot9, Shot10, Shot11, Shot12, Shot13, Shot14, Shot15, Shot16, Shot17, Shot18, Shot19, Shot20, Shot21, Shot22, Shot23, Shot24, Shot25, Shot26, Shot27, Shot28, Shot29, Shot30, Shot31, Shot32, Shot33, Shot34, Shot35, Shot36, Shot37, Shot38, Shot39, Shot40, Shot41, Shot42, Shot43, Shot44, Shot45, Shot46, Shot47, Shot48, Shot49 };
        try { Shot0(99); } catch { }
        Clear();
        for (int i = 0; i < shots.Length; i++)
        {
            if (only.Count > 0 && !only.Contains(i)) continue;
            try { shots[i](i); }
            catch (System.Exception e) { log.AppendLine($"shot{i} failed: {e}"); }
            Clear();
        }
        System.IO.File.WriteAllText("Logs/Staged/log.txt", log.ToString());
    }

    // ------------------------------------------------------------------ the shots

    // ------------------------------------------------------------------ night and orc shots

    // Orc crew on a night street, caught between police headlights and the light bars behind them
    private static void Shot8(int n)
    {
        SetTime(0.0f);
        Crime(spawner.armedRobberyPrefab, P(-40f, 4.4f), 0.35f, D(1f, 0f));
        Car(P(-26f, 8.2f), D(-1f, -0.35f), true);
        Car(P(-26f, 0.4f), D(-1f, 0.35f), true);
        Car(P(-51f, 6.5f), D(1f, -0.2f), true);
        Night();
        Render(n, Up(P(-31.5f, 3.2f), 1.1f), Up(P(-40f, 4.4f), 1.5f), 46f);
    }

    // Orc crew in silhouette against a cruiser's headlights
    private static void Shot9(int n)
    {
        SetTime(0.0f);
        Crime(spawner.bombPlantPrefab, P(-38f, 4.4f), 0.5f, D(1f, 0f));
        Car(P(-27.5f, 4.6f), D(-1f, 0.05f), true);
        Night();
        Render(n, Up(P(-43f, 3.4f), 0.8f), Up(P(-28f, 4.6f), 1.5f), 50f);
    }

    // Orcs outside the casino at night
    private static void Shot10(int n)
    {
        SetTime(0.02f);
        Vector3 c = P(-182f, -373f, 20f);
        Crime(spawner.armedRobberyPrefab, c, 0.6f, D(0f, 1f));
        Car(P(-187.5f, -368f, 20f), D(0.6f, -1f), true);
        Car(P(-176.5f, -368.5f, 20f), D(-0.6f, -1f), true);
        Night();
        Render(n, Up(c + new Vector3(-1.5f, 0f, 15f), 1.9f), Up(c + new Vector3(0f, 0f, -6f), 3.2f), 52f);
    }

    // Three cruisers on a night street, headlights and light bars on
    private static void Shot11(int n)
    {
        SetTime(0.0f);
        Car(P(-36f, 2.6f), D(1f, 0.08f), true);
        Car(P(-43f, 6.0f), D(1f, -0.05f), true);
        Car(P(-51f, 2.8f), D(1f, 0.04f), true);
        Night();
        Render(n, Up(P(-26.5f, 1.4f), 0.55f), Up(P(-40f, 4.4f), 1.0f), 38f);
    }

    // Night road block: two cruisers angled across the street, nose to nose
    private static void Shot12(int n)
    {
        SetTime(0.97f);
        Car(P(-42f, 2.4f), D(1f, 0.9f), true);
        Car(P(-42f, 7.0f), D(1f, -0.9f), true);
        Officer(P(-38.6f, 4.7f), D(1f, 0.1f), "HumanShooting1h_FBX", 0.3f, 3, true);
        Night();
        Render(n, Up(P(-31f, 4.0f), 1.0f), Up(P(-42f, 4.6f), 1.1f), 42f);
    }

    // A cruiser waiting outside the precinct at night
    private static void Shot13(int n)
    {
        SetTime(0.03f);
        Vector3 c = P(-106f, 24f);
        Vector3 s = D(0.26f, 0.97f);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        Car(c + side * 1.5f, Quaternion.Euler(0f, -30f, 0f) * -s, true);
        Officer(c - side * 1.6f - s * 0.5f, -s, "HumanIdle_FBX", 0.5f, 5, false);
        Night();
        Render(n, Up(c - s * 8f - side * 2.5f, 1.0f), Up(c + s * 1f, 1.6f), 44f);
    }

    // ------------------------------------------------------------------ Steam cover: orcs fighting officers

    // Two melee orcs and a ranged orc mid-fight with three officers on a Hannara street, golden hour,
    // a cruiser with its lights on behind the officers. Subjects centred, heads in the upper part.
    private static void CoverScene()
    {
        Crime(spawner.armedRobberyPrefab, P(-43f, 4.4f), 0.45f, D(1f, 0f));
        KeepOrcs(2, 1);
        Officer(P(-36.6f, 3.3f), D(-1f, 0.1f), "HumanShooting1h_FBX", 0.25f, 0, true);
        Officer(P(-36.0f, 5.5f), D(-1f, -0.05f), "HumanShooting1h_FBX", 0.5f, 3, true);
        Officer(P(-37.3f, 6.9f), D(-1f, -0.35f), "HumanRun_FBX", 0.35f, 5, false);
        Car(P(-31f, 4.0f), D(-1f, 0.3f), true);
        Car(P(-32.5f, 9.2f), D(-0.6f, -1f), true);
        SetTime(0.71f);
        Dusk();
    }

    // Golden-hour stills with the night extras: street lamps, headlights and light-bar glow, bloom,
    // but the daylight fill kept
    private static void Dusk()
    {
        Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, gr = RenderSettings.ambientGroundColor, amb = RenderSettings.ambientLight;
        Night();
        RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = gr; RenderSettings.ambientLight = amb;
    }

    // Keep only this many melee and ranged orcs from the staged crime, pulled towards the officers
    private static float RangedPose = 0.62f;
    private static Vector3 coverC = new Vector3(-38.5f, 0f, 4.8f);

    private static void KeepOrcs(int melee, int ranged)
    {
        GameObject crime = staged.Count > 0 ? staged[staged.Count - 1] : null;
        if (crime == null) return;
        int m = 0, r = 0;
        foreach (Animator a in crime.GetComponentsInChildren<Animator>(true))
        {
            Transform who = a.transform.parent != crime.transform && a.transform.parent != null ? a.transform.parent : a.transform;
            bool isRanged = who.GetComponentInChildren<RangedOrcEnemy>(true) != null || who.name.Contains("Ranged");
            bool isMelee = !isRanged && (who.GetComponentInChildren<MeleeOrcEnemy>(true) != null || who.name.Contains("Melee"));
            bool keep = isRanged ? r++ < ranged : isMelee && m++ < melee;
            if (!keep) { who.gameObject.SetActive(false); continue; }
            // close the gap: melee orcs right up on the officers, the thrower a little back
            Vector3 p = who.position;
            p.x = coverC.x + (isRanged ? -2.5f : (m == 1 ? -0.8f : -1.4f));
            p.z = coverC.z + (isRanged ? 0.1f : (m == 1 ? -1.2f : 1.2f));
            p.y = Ground(p);
            who.position = p;
            log.AppendLine($"  kept {who.name} at {p}");
            if (isRanged) // wound up with the boulder overhead, not stooping for it
                for (int i = 0; i < poses.Count; i++)
                    if (poses[i].go == a.gameObject) poses[i] = (a.gameObject, poses[i].clip, RangedPose * poses[i].clip.length);
        }
    }

    // The same fight in Morgatelis, on the street between its two towers, cameras low and looking up
    private static void MorgScene()
    {
        coverC = new Vector3(-21f, 0f, -289f);
        Vector3 c = P(coverC.x, coverC.z, 8f);
        // the city's own walkers out of the shot
        foreach (NPCWaypoints w in Object.FindObjectsByType<NPCWaypoints>(FindObjectsSortMode.None))
            if ((w.transform.position - c).sqrMagnitude < 45f * 45f) w.gameObject.SetActive(false);
        Crime(spawner.armedRobberyPrefab, c + new Vector3(-4.5f, 0f, 0f), 0.45f, D(1f, 0f));
        KeepOrcs(2, 1);
        Officer(c + new Vector3(1.9f, 0f, -1.5f), D(-1f, 0.1f), "HumanShooting1h_FBX", 0.25f, 0, true);
        Officer(c + new Vector3(2.5f, 0f, 0.7f), D(-1f, -0.05f), "HumanShooting1h_FBX", 0.5f, 3, true);
        Officer(c + new Vector3(1.2f, 0f, 2.1f), D(-1f, -0.35f), "HumanRun_FBX", 0.35f, 5, false);
        Car(c + new Vector3(7.5f, 0f, -0.9f), D(-1f, 0.3f), true);
        Car(c + new Vector3(10.5f, 0f, 2.0f), D(-1f, -0.45f), true);
        SetTime(0.71f);
        Dusk();
        coverC = new Vector3(-38.5f, 0f, 4.8f);
    }

    // ------------------------------------------------------------------ Steam screenshot gallery (shots 26-38)

    private static int carBody = -1; // which garage body the next Car() shows (-1: the default cruiser)

    // A city NPC prefab, scripts off, posed on the first clip whose name has one of the hints
    private static GameObject Npc(string path, Vector3 at, Vector3 facing, float t, params string[] hints)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { log.AppendLine("  no prefab " + path); return null; }
        GameObject g = Object.Instantiate(prefab);
        g.name = "StagedNpc";
        staged.Add(g);
        foreach (MonoBehaviour b in g.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
        foreach (Canvas cv in g.GetComponentsInChildren<Canvas>(true)) cv.gameObject.SetActive(false);
        foreach (ParticleSystem ps in g.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
        foreach (Transform tr in g.GetComponentsInChildren<Transform>(true))
            if (tr.name.Contains("PressE") || tr.name.Contains("MapMarker") || tr.name.Contains("GodRay")) tr.gameObject.SetActive(false);
        foreach (UnityEngine.AI.NavMeshAgent a in g.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) a.enabled = false;
        foreach (Rigidbody rb in g.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
        at.y = Ground(at);
        facing.y = 0f;
        g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.normalized));
        foreach (Animator a in g.GetComponentsInChildren<Animator>(true))
        {
            if (a.runtimeAnimatorController == null) continue;
            AnimationClip[] clips = a.runtimeAnimatorController.animationClips;
            if (clips.Length == 0) continue;
            AnimationClip pick = clips[0];
            bool found = false;
            foreach (string h in hints)
            {
                foreach (AnimationClip cl in clips) if (cl.name.IndexOf(h, System.StringComparison.OrdinalIgnoreCase) >= 0) { pick = cl; found = true; break; }
                if (found) break;
            }
            poses.Add((a.gameObject, pick, t * pick.length));
            log.AppendLine($"  npc {g.name}/{a.name} pose {pick.name}");
        }
        return g;
    }

    // Keep the city's own walkers out of a shot
    private static void ClearWalkers(Vector3 c, float r)
    {
        foreach (NPCWaypoints w in Object.FindObjectsByType<NPCWaypoints>(FindObjectsSortMode.None))
            if ((w.transform.position - c).sqrMagnitude < r * r) w.gameObject.SetActive(false);
    }

    // District establishing shots: high and oblique, warm afternoon light
    private static void Aerial(int n, Vector3 from, Vector3 to, float fov, float time, bool night)
    {
        SetTime(time);
        if (night) Night();
        Render(n, from, to, fov);
    }

    private static void Shot26(int n) => Aerial(n, new Vector3(95f, 75f, -75f), new Vector3(-40f, 0f, 75f), 55f, 0.62f, false);     // Hannara from the south-east, the station beyond
    private static void Shot27(int n) => Aerial(n, new Vector3(330f, 60f, -60f), new Vector3(200f, 0f, -175f), 55f, 0.62f, false);  // DelDedria's gang blocks from the north-east
    private static void Shot28(int n) => Aerial(n, new Vector3(110f, 45f, -270f), new Vector3(-60f, 30f, -300f), 52f, 0.66f, false); // Morgatelis towers from the east
    private static void Shot29(int n) => Aerial(n, new Vector3(320f, 55f, 200f), new Vector3(430f, 0f, 60f), 55f, 0.62f, false);    // Colezaria's yards and tanks from the north-west

    private static void Shot30(int n) // Morgatelis at night: tower windows and street lamps lit
    {
        Car(P(-21f, -289f, 8f), D(-1f, 0.1f), true);
        Car(P(-30f, -287.5f, 8f), D(1f, 0.05f), true);
        Aerial(n, new Vector3(60f, 30f, -330f), new Vector3(-50f, 22f, -290f), 55f, 0.02f, true);
    }

    private static void Shot31(int n) // Hannara at night from above the main street, lamps and porch lights on
        => Aerial(n, new Vector3(40f, 38f, -40f), new Vector3(-50f, 0f, 50f), 55f, 0.02f, true);

    private static void Shot32(int n) // the city's races side by side on a Hannara sidewalk: human, elf, orc, goblin, and an officer
    {
        Vector3 c = P(-39.5f, 9.6f);
        ClearWalkers(c, 30f);
        Vector3 f = D(0f, -1f);
        Npc("Assets/Prefabs/NPCs/CityNPCs/Humans/IdleHumanNPC.prefab", c + new Vector3(-3.2f, 0f, 0.2f), D(0.25f, -1f), 0.3f, "Idle");
        Npc("Assets/Prefabs/NPCs/CityNPCs/Elves/WalkingElfNPC.prefab", c + new Vector3(-1.6f, 0f, -0.1f), D(0.15f, -1f), 0.3f, "Idle", "Walk");
        Npc("Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC1.prefab", c + new Vector3(0.1f, 0f, 0.2f), f, 0.3f, "Idle");
        Npc("Assets/Prefabs/NPCs/Goblins/GoblinGraffitiEnemy.prefab", c + new Vector3(1.6f, 0f, -0.1f), D(-0.15f, -1f), 0.45f, "Spray");
        Officer(c + new Vector3(3.2f, 0f, 0.2f), D(-0.25f, -1f), "HumanIdle_FBX", 0.3f, 2, false);
        SetTime(0.5f);
        Render(n, Up(c + new Vector3(0f, 0f, -7.6f), 0.9f), Up(c + new Vector3(0f, 0f, 0f), 1.1f), 48f);
    }

    private static void Shot33(int n) // the garage: four car bodies parked nose to tail on a Hannara street
    {
        Vector3 c = P(-40f, 4.4f);
        ClearWalkers(c, 40f);
        for (int i = 0; i < 4; i++)
        {
            carBody = i;
            Car(c + new Vector3(-9f + i * 6f, 0f, (i % 2 == 0 ? -1.6f : 1.6f)), D(1f, i % 2 == 0 ? 0.06f : -0.06f), i == 3);
        }
        carBody = -1;
        SetTime(0.63f);
        Render(n, Up(c + new Vector3(14f, 0f, -7f), 1.3f), Up(c + new Vector3(0f, 0f, 0f), 0.8f), 52f);
    }

    private static void Shot34(int n) // the station at dusk from down the street, cruisers out front with their bars lit, officers at the doors
    {
        Vector3 c = P(-106f, 25f);
        ClearWalkers(c, 40f);
        Car(P(-100f, 17.5f), D(-0.5f, 1f), true);
        Car(P(-99.5f, 30.5f), D(-0.5f, -1f), true);
        Officer(P(-105f, 22.5f), D(1f, -0.2f), "HumanIdle_FBX", 0.2f, 1, false);
        Officer(P(-105.2f, 26.8f), D(1f, 0.15f), "HumanIdle_FBX", 0.6f, 4, false);
        SetTime(0.73f);
        Dusk();
        Render(n, Up(P(-96f, 7f), 2.4f), Up(P(-107f, 25f), 3.2f), 52f);
    }

    private static void Shot35(int n) // the Final Stand: gangs pouring up the street at the station, officers holding its doors
    {
        Vector3 c = P(-106f, 25f);
        ClearWalkers(c, 50f);
        Crime(spawner.armedRobberyPrefab, P(-98.5f, 12f), 0.45f, D(-0.4f, 1f));
        Crime(spawner.streetFightPrefab, P(-97.5f, 4f), 0.4f, D(-0.3f, 1f));
        Officer(P(-103.5f, 21.5f), D(0.35f, -1f), "HumanShooting1h_FBX", 0.25f, 0, true);
        Officer(P(-105.5f, 23f), D(0.25f, -1f), "HumanShooting1h_FBX", 0.5f, 3, true);
        Officer(P(-101.5f, 23.5f), D(0.15f, -1f), "HumanShooting1h_FBX", 0.7f, 5, true);
        SetTime(0.73f);
        Dusk();
        Render(n, Up(P(-103.5f, 27.5f), 1.5f), Up(P(-98.5f, 9f), 1.3f), 52f);
    }

    // A fresh tag on whatever wall is in this direction from p
    private static void Tag(Vector3 p, Vector3 dir, float along)
    {
        if (!Physics.Raycast(p + Vector3.up * 1.5f, dir, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore)) { log.AppendLine("  no wall for tag"); return; }
        Vector3 n = hit.normal; n.y = 0f; n.Normalize();
        GameObject tag = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(tag.GetComponent<Collider>());
        tag.name = "StagedTag";
        Vector3 at = hit.point + n * 0.03f + Vector3.Cross(Vector3.up, n) * along;
        at.y = p.y + 1.55f;
        tag.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-n));
        tag.transform.localScale = new Vector3(2.6f, 1.3f, 1f);
        tag.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = TagTexture() };
        staged.Add(tag);
    }

    private static void Shot36(int n) // graffiti in Hannara: a goblin tagging a wall as an officer runs up
    {
        Vector3 c = Loc(spawner.graffitiLocations, 0);
        ClearWalkers(c, 30f);
        Crime(spawner.graffitiPrefab, c, 0.45f, Vector3.zero);
        Vector3 g = c;
        foreach (Animator a in staged[staged.Count - 1].GetComponentsInChildren<Animator>()) { g = a.transform.position; break; }
        log.AppendLine("  goblin at " + g);
        Tag(g + new Vector3(0f, 0f, 3f), Vector3.back, 0.6f);
        Officer(g + new Vector3(-2.2f, 0f, 3.2f), D(0.8f, -1f), "HumanRun_FBX", 0.35f, 4, false);
        SetTime(0.45f);
        Render(n, Up(g + new Vector3(-1.5f, 0f, 6f), 1.0f), Up(g + new Vector3(0f, 0f, -0.5f), 1.4f), 55f);
    }

    // a street fight in DelDedria, cruiser pulling up
    private static void Shot37(int n) // a street fight in DelDedria, cruiser pulling up
    {
        Vector3 c = Loc(spawner.streetFightLocations, 4);
        ClearWalkers(c, 30f);
        Vector3 s = StreetDir(c);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        Crime(spawner.streetFightPrefab, c, 0.4f, Vector3.zero);
        Car(c + s * 9f + side * 2f, -s, true);
        Officer(c + s * 5f - side * 1f, -s, "HumanRun_FBX", 0.6f, 2, false);
        SetTime(0.55f);
        Render(n, Up(c - s * 6f + side * 4f, 1.5f), Up(c + s * 2f, 1.1f), 50f);
    }

    private static void Shot38(int n) // a drug deal in a Colezaria courtyard, a cruiser rolling up
    {
        Vector3 c = Loc(spawner.drugDealLocations, 3);
        ClearWalkers(c, 30f);
        Vector3 s = StreetDir(c);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        Crime(spawner.drugDealPrefab, c, 0.8f, s);
        Car(c + s * 8f, -s, true);
        Officer(c + s * 4.5f + side * 1.5f, -s, "HumanPullingOut1h_002_FBX", 0.8f, 3, true);
        SetTime(0.6f);
        Render(n, Up(c + new Vector3(5.5f, 0f, -5f), 1.4f), Up(c + new Vector3(-2f, 0f, 0.5f), 1.1f), 50f);
    }

    // Avatar: an orc's face, three-quarter, close and a touch below eye level, Morgatelis towers glowing behind
    private static void Shot39(int n)
    {
        Vector3 c = P(-21f, -289f, 8f);
        ClearWalkers(c, 40f);
        Vector3 toCam = D(1f, -0.55f);
        GameObject orc = Npc("Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC1.prefab", c, Quaternion.Euler(0f, 255f, 0f) * toCam, 0.35f, "Idle");
        Vector3 head = c + Vector3.up * 1.9f;
        if (orc != null)
            foreach (Transform t in orc.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith("Head")) log.AppendLine("  head bone " + t.name + " " + t.position);
                if (t.name.EndsWith("_Head") && t.name.Contains("QuickRig")) head = t.position;
            }
            bool rig = false;
            foreach (Transform t in orc.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("QuickRig") && t.name.EndsWith("_Head")) rig = true;
            if (!rig) foreach (SkinnedMeshRenderer r in orc.GetComponentsInChildren<SkinnedMeshRenderer>()) { head = new Vector3(r.bounds.center.x, r.bounds.max.y - 0.32f, r.bounds.center.z); log.AppendLine("  icon head from bounds " + head); break; }
        if (orc != null) foreach (SkinnedMeshRenderer r in orc.GetComponentsInChildren<SkinnedMeshRenderer>()) log.AppendLine("  smr " + r.name + " " + r.bounds.center + " " + r.bounds.size + " active " + r.gameObject.activeInHierarchy);
        log.AppendLine("  orc head " + head);
        var key = new GameObject("StagedAvatarKey").AddComponent<Light>(); // a warm key on the face, like the low sun
        key.type = LightType.Spot; key.color = new Color(1f, 0.75f, 0.5f); key.intensity = 12f; key.range = 12f; key.spotAngle = 40f;
        Vector3 kp = head + Quaternion.Euler(0f, 50f, 0f) * toCam * 3f + Vector3.up * 0.8f;
        key.transform.SetPositionAndRotation(kp, Quaternion.LookRotation(head - kp));
        staged.Add(key.gameObject);
        SetTime(0.71f);
        Dusk();
        Render(n, head + toCam * 1.7f - Vector3.up * 0.15f, head + Vector3.up * 0.0f, 30f);
    }

    // The game's icon: an orc head and shoulders on a transparent background, rendered crisp at 1024
    private static bool isolate; // render only layer 31 onto a clear background
    private static System.Func<(Vector3, Vector3)> reframe; // camera worked out after the pose is sampled
    private static void IconShot(int n, string prefab, float yaw = 262f)
    {
        Vector3 c = P(-21f, -289f, 8f);
        Vector3 toCam = D(1f, -0.55f);
        GameObject orc = Npc(prefab, c, Quaternion.Euler(0f, yaw, 0f) * toCam, 0.35f, "Idle");
        Vector3 head = c + Vector3.up * 1.9f;
        if (orc != null)
        {
            foreach (Transform t in orc.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 31;
                if (t.name.EndsWith("_Head") && t.name.Contains("QuickRig")) head = t.position;
            }
        }
        SetTime(0.5f);
        isolate = true;
        GameObject who = orc;
        reframe = () =>
        {
            Vector3 h = head;
            Transform best = null;
            if (who != null) foreach (Transform t in who.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("Head") && (best == null || t.name.Contains("QuickRig"))) best = t;
            if (best != null) h = best.position + Vector3.up * 0.08f;
            log.AppendLine("  icon head " + (best ? best.name : "-") + " " + h);
            return (h + toCam * 3.2f - Vector3.up * 0.2f, h - Vector3.up * 0.42f);
        };
        Render(n, head + toCam * 2.6f, head, 30f);
        isolate = false;
    }
    private static void Shot40(int n) => IconShot(n, "Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC1.prefab");
    private static void Shot41(int n) => IconShot(n, "Assets/Prefabs/NPCs/CityNPCs/Orcs/IdleOrcNPC2.prefab");
    private static void Shot42(int n) => IconShot(n, "Assets/Prefabs/NPCs/Orcs/MeleeOrcEnemy.prefab", 348f);

    // Check: two ranged orcs with their random colours, arms in skin
    private static void Shot43(int n)
    {
        Vector3 c = P(-39.5f, 9.6f);
        ClearWalkers(c, 30f);
        for (int i = 0; i < 3; i++)
        {
            GameObject o = Npc("Assets/Prefabs/NPCs/Orcs/RangedOrcEnemy.prefab", c + new Vector3(-2.2f + i * 2.2f, 0f, 0f), D(0f, -1f), 0.3f, "Idle");
            if (o == null) continue;
            var look = o.AddComponent<EnemyLook>();
            typeof(EnemyLook).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(look, null);
        }
        SetTime(0.5f);
        Render(n, Up(c + new Vector3(0f, 0f, -6.5f), 1.2f), Up(c, 1.2f), 45f);
    }

    // Scout: the DelDedria bank and its lot, from the north, high
    private static void Shot44(int n)
    {
        Vector3 c = P(164f, -72f);
        SetTime(0.5f);
        Render(n, Up(c + new Vector3(0f, 0f, 32f), 22f), Up(c, 0f), 60f);
    }

    // Check: the bank robbery's crew, every wave shown, in the lot out front
    private static void Shot45(int n)
    {
        GameObject heist = CasinoHeist.Build(4242, spawner, true);
        if (heist == null) { log.AppendLine("no bank heist"); return; }
        staged.Add(heist);
        foreach (Transform w in heist.transform) { w.gameObject.SetActive(true); foreach (Transform o in w) log.AppendLine("orc at " + o.position); }
        Vector3 c = P(164f, -72f);
        SetTime(0.5f);
        Render(n, Up(c + new Vector3(0f, 0f, 32f), 22f), Up(c, 0f), 60f);
    }

    // Scouts: Hannara building pairs that overlap, and two that float
    private static void Shot46(int n) { Vector3 c = P(-147.2f, 43.1f); SetTime(0.5f); Render(n, Up(c + new Vector3(24f, 0f, 2f), 7f), Up(c, 4f), 55f); }
    private static void Shot47(int n) { Vector3 c = P(-54.9f, -11.8f); SetTime(0.5f); Render(n, Up(c + new Vector3(0.5f, 0f, 0.5f), 60f), Up(c, 0f), 50f); }
    private static void Shot48(int n) { Vector3 c = P(-30.8f, 110f); SetTime(0.5f); Render(n, Up(c + new Vector3(0.5f, 0f, 0.5f), 60f), Up(c, 0f), 50f); }
    private static void Shot49(int n) { Vector3 c = P(-30.8f, 110f); SetTime(0.5f); Render(n, Up(c + new Vector3(-26f, 0f, -10f), 9f), Up(c + new Vector3(0f, 0f, 2f), 3f), 60f); }

    // Bomb plant on the casino steps at golden hour: orcs round the bomb, officers moving in from the street
    private static void CasinoScene()
    {
        Vector3 c = P(-182f, -379.5f, 20f);
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) // the street's traffic cones out of the foreground
            if ((r.name.IndexOf("cone", System.StringComparison.OrdinalIgnoreCase) >= 0 || (r.transform.parent != null && r.transform.parent.name.IndexOf("cone", System.StringComparison.OrdinalIgnoreCase) >= 0)) && (r.transform.position - c).sqrMagnitude < 35f * 35f) r.enabled = false;
        foreach (NPCWaypoints w in Object.FindObjectsByType<NPCWaypoints>(FindObjectsSortMode.None))
            if ((w.transform.position - c).sqrMagnitude < 45f * 45f) w.gameObject.SetActive(false);
        Crime(spawner.bombPlantPrefab, c, 0.6f, D(0f, 1f));
        Officer(c + new Vector3(-1.8f, 0f, 10.5f), D(0.1f, -1f), "HumanShooting1h_FBX", 0.25f, 0, true);
        Officer(c + new Vector3(1.6f, 0f, 11.3f), D(-0.1f, -1f), "HumanShooting1h_FBX", 0.5f, 3, true);
        Officer(c + new Vector3(3.6f, 0f, 12.6f), D(-0.4f, -1f), "HumanRun_FBX", 0.35f, 5, false);
        Car(P(-186.5f, -363.5f, 20f), D(0.6f, -1f), true);
        Car(P(-177f, -363f, 20f), D(-0.6f, -1f), true);
        SetTime(0.71f);
        Dusk();
        // the casino front faces away from the low sun: a warm wash from across the street, like the lot lights
        var fill = new GameObject("StagedCasinoFill").AddComponent<Light>();
        fill.type = LightType.Spot; fill.color = new Color(1f, 0.72f, 0.45f); fill.intensity = 250f; fill.range = 45f; fill.spotAngle = 75f; fill.shadows = LightShadows.Soft;
        fill.transform.SetPositionAndRotation(c + new Vector3(2f, 9f, 16f), Quaternion.LookRotation(c + new Vector3(0f, 2f, -6f) - (c + new Vector3(2f, 9f, 16f))));
        staged.Add(fill.gameObject);
    }

    private static void Shot23(int n) // from behind the officers, low, the casino front filling the frame
    {
        CasinoScene();
        Vector3 c = P(-182f, -379.5f, 20f);
        Render(n, Up(c + new Vector3(0.3f, 0f, 19f), 0.5f), Up(c + new Vector3(0f, 0f, -3f), 2.6f), 50f);
    }

    private static void Shot24(int n) // three-quarter from the north-east, officers left, orcs and bomb before the casino doors
    {
        CasinoScene();
        Vector3 c = P(-182f, -379.5f, 20f);
        Render(n, Up(c + new Vector3(10f, 0f, 12.5f), 0.5f), Up(c + new Vector3(0f, 0f, 2.5f), 2.2f), 54f);
    }

    private static void Shot25(int n) // three-quarter from the north-west, the casino sign over the stand-off
    {
        CasinoScene();
        Vector3 c = P(-182f, -379.5f, 20f);
        Render(n, Up(c + new Vector3(-9f, 0f, 9.5f), 0.5f), Up(c + new Vector3(-0.5f, 0f, -1.5f), 2.2f), 52f);
    }

    // Morgatelis again, no officers: one ranged orc winding up a boulder, a goblin tagging the north wall
    private static System.Action afterPose;
    private static Vector3 gobAt, orcAt, tagAt;

    private static void GoblinScene()
    {
        coverC = new Vector3(-21f, 0f, -289f);
        Vector3 c = P(coverC.x, coverC.z, 8f);
        foreach (NPCWaypoints w in Object.FindObjectsByType<NPCWaypoints>(FindObjectsSortMode.None))
            if ((w.transform.position - c).sqrMagnitude < 45f * 45f) w.gameObject.SetActive(false);
        // the wall: the long dark slab south of the street, so the tag pops and the lit towers sit up the street
        Vector3 probe = c + new Vector3(-7f, 1.2f, 0f);
        RaycastHit wall = default;
        bool north = false;
        var hits = Physics.RaycastAll(probe, Vector3.back, 25f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits) if (h.collider.bounds.size.y > 4f && Mathf.Abs(h.normal.y) < 0.3f) { wall = h; north = true; break; }
        RaycastHit south;
        bool hasSouth = Physics.Raycast(probe, Vector3.forward, out south, 20f, ~0, QueryTriggerInteraction.Ignore);
        log.AppendLine($"  wall north {north} {(north ? wall.point + " " + wall.collider.name + " n" + wall.normal : "")} south {hasSouth} {(hasSouth ? south.point + " " + south.collider.name : "")}");
        if (!north) { wall.point = c + new Vector3(-7f, 1.2f, -10.3f); wall.normal = Vector3.forward; }
        Vector3 n = wall.normal; n.y = 0f; n.Normalize();
        // goblin a step off the wall, facing it, arm up at the paint
        GameObject gp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NPCs/Goblins/GoblinGraffitiEnemy.prefab");
        GameObject gob = Object.Instantiate(gp);
        gob.name = "StagedGoblin";
        staged.Add(gob);
        foreach (MonoBehaviour b in gob.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
        foreach (Canvas cv in gob.GetComponentsInChildren<Canvas>(true)) cv.gameObject.SetActive(false);
        foreach (Transform tr in gob.GetComponentsInChildren<Transform>(true))
            if (tr.name.Contains("PressE") || tr.name.Contains("MapMarker") || tr.name.Contains("GodRay")) tr.gameObject.SetActive(false);
        ParticleSystem spray = null;
        foreach (ParticleSystem ps in gob.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (spray == null && ps.transform.name == "SprayPaint") { spray = ps; ps.gameObject.SetActive(true); }
            else if (ps.transform.parent == null || ps.transform.parent.name != "SprayPaint") ps.gameObject.SetActive(false);
        }
        gobAt = wall.point + n * 0.75f; gobAt.y = Ground(new Vector3(gobAt.x, c.y - 1f, gobAt.z)); // street level, not a ledge
        gob.transform.SetPositionAndRotation(gobAt, Quaternion.LookRotation(-n) * Quaternion.Euler(0f, 20f, 0f));
        foreach (Animator a in gob.GetComponentsInChildren<Animator>(true))
        {
            if (a.runtimeAnimatorController == null) continue;
            AnimationClip pick = a.runtimeAnimatorController.animationClips[0];
            foreach (AnimationClip cl in a.runtimeAnimatorController.animationClips)
                if (cl.name.Contains("Spray")) { pick = cl; break; }
            poses.Add((a.gameObject, pick, 0.45f * pick.length));
            log.AppendLine($"  goblin {a.name} pose {pick.name}");
        }
        // a fresh tag on the wall beside and above the goblin
        tagAt = wall.point + n * 0.03f + Vector3.Cross(Vector3.up, n) * 0.9f;
        tagAt.y = gobAt.y + 1.55f;
        GameObject tag = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(tag.GetComponent<Collider>());
        tag.name = "StagedTag";
        tag.transform.SetPositionAndRotation(tagAt, Quaternion.LookRotation(-n));
        tag.transform.localScale = new Vector3(2.6f, 1.3f, 1f);
        var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = TagTexture() };
        tag.GetComponent<MeshRenderer>().sharedMaterial = mat;
        staged.Add(tag);
        // the orc out in the street, boulder overhead, throwing up the street
        Crime(spawner.armedRobberyPrefab, c + new Vector3(-4.5f, 0f, 0f), 0.45f, D(1f, 0f));
        KeepOrcs(0, 1);
        GameObject crime = staged[staged.Count - 1];
        foreach (Transform who in crime.transform)
            if (who.gameObject.activeSelf && who.GetComponentInChildren<Animator>() != null)
            {
                orcAt = gobAt + n * 3.6f + Vector3.Cross(Vector3.up, n) * 2.4f;
                orcAt.y = Ground(new Vector3(orcAt.x, c.y - 1f, orcAt.z));
                who.position = orcAt;
                Animator oa = who.GetComponentInChildren<Animator>();
                who.rotation = Quaternion.LookRotation(D(1f, 0.15f)) * Quaternion.Inverse(Quaternion.Euler(0f, oa.transform.localEulerAngles.y, 0f));
                log.AppendLine($"  orc {who.name} at {orcAt}");
            }
        afterPose = () =>
        {
            if (spray == null) return;
            var main = spray.main; main.simulationSpeed = 1f;
            spray.Simulate(1.2f, true, true);
            spray.Pause(true);
        };
        SetTime(0.71f);
        Dusk();
        coverC = new Vector3(-38.5f, 0f, 4.8f);
    }

    // Bright two-colour throw-up with a dark outline and a few drips, painted with soft round "nozzle" dabs
    private static Texture2D TagTexture()
    {
        int w = 512, h = 256;
        var px = new Color[w * h];
        var rnd = new System.Random(7);
        void Dab(float x, float y, float r, Color col)
        {
            for (int j = (int)(y - r); j <= (int)(y + r); j++)
                for (int i = (int)(x - r); i <= (int)(x + r); i++)
                {
                    if (i < 0 || j < 0 || i >= w || j >= h) continue;
                    float d = Mathf.Sqrt((i - x) * (i - x) + (j - y) * (j - y)) / r;
                    if (d > 1f) continue;
                    float a = Mathf.Clamp01((1f - d) * 2.2f) * col.a;
                    Color o = px[j * w + i];
                    float oa = a + o.a * (1f - a);
                    px[j * w + i] = oa <= 0f ? o : new Color((col.r * a + o.r * o.a * (1f - a)) / oa, (col.g * a + o.g * o.a * (1f - a)) / oa, (col.b * a + o.b * o.a * (1f - a)) / oa, oa);
                }
        }
        // letter strokes as polylines in 0..1 space (a bubbly "ORK")
        var strokes = new List<Vector2[]>
        {
            Ring(0.17f, 0.52f, 0.12f, 0.3f), // O
            new[] { new Vector2(0.36f, 0.2f), new Vector2(0.37f, 0.82f), new Vector2(0.5f, 0.8f), new Vector2(0.53f, 0.64f), new Vector2(0.4f, 0.52f), new Vector2(0.55f, 0.22f) }, // R
            new[] { new Vector2(0.63f, 0.18f), new Vector2(0.64f, 0.84f) }, // K
            new[] { new Vector2(0.8f, 0.82f), new Vector2(0.65f, 0.5f), new Vector2(0.82f, 0.18f) },
            new[] { new Vector2(0.86f, 0.3f), new Vector2(0.9f, 0.86f) }, // !
        };
        Color outline = new Color(0.08f, 0.05f, 0.12f, 1f), fillA = new Color(1f, 0.15f, 0.65f, 1f), fillB = new Color(0.1f, 0.95f, 0.9f, 1f), shine = new Color(1f, 1f, 1f, 0.9f);
        foreach (float pass in new[] { 0f, 1f, 2f })
            foreach (var s in strokes)
                for (int k = 0; k < s.Length - 1; k++)
                    for (float t = 0f; t <= 1f; t += 0.004f)
                    {
                        Vector2 p = Vector2.Lerp(s[k], s[k + 1], t);
                        float x = p.x * w, y = p.y * h;
                        if (pass == 0f) Dab(x, y, 26f, outline);
                        else if (pass == 1f) Dab(x, y, 19f, Color.Lerp(fillB, fillA, p.y + (float)rnd.NextDouble() * 0.1f));
                        else if (rnd.NextDouble() < 0.02) Dab(x - 6f, y + 6f, 4f, shine);
                    }
        for (int d = 0; d < 9; d++) // drips
        {
            float x = (0.1f + 0.8f * (float)rnd.NextDouble()) * w, y = 0.2f * h, len = 20f + 50f * (float)rnd.NextDouble();
            for (float t = 0f; t < len; t += 1f) Dab(x, y - t, 3.2f - t / len * 1.5f, fillB);
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    private static Vector2[] Ring(float cx, float cy, float rx, float ry)
    {
        var r = new Vector2[25];
        for (int i = 0; i < 25; i++) { float a = i / 24f * Mathf.PI * 2f; r[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry); }
        return r;
    }

    // low and close, aimed just above the feet so heads sit high in frame and the tower and wall fill the rest
    private static void GobCam(int n, float dx, float dz, float dist, float fov, float orcTurn)
    {
        GoblinScene();
        foreach (Transform who in staged[staged.Count - 1].transform) // turn the orc to wind up at the camera
            if (who.gameObject.activeSelf && who.GetComponentInChildren<Animator>() != null) who.Rotate(0f, orcTurn, 0f, Space.World);
        Vector3 mid = (orcAt + gobAt) * 0.5f;
        Render(n, Up(mid + D(dx, dz) * dist, 0.35f), Up(mid, 0.75f), fov);
    }

    private static void Shot20(int n) => GobCam(n, 1f, 0.35f, 9f, 50f, 160f);   // from the east along the wall: tag and goblin left, orc right, towers behind
    private static void Shot21(int n) => GobCam(n, 1f, 0.9f, 9f, 50f, 140f);    // from the north-east, more of the tagged wall
    private static void Shot22(int n) => GobCam(n, -1f, 0.55f, 9f, 50f, 30f);  // from the north-west, the goblin nearer, the orc beyond

    private static void Shot17(int n) // from the south-east, low, looking up towards the north-west tower
    {
        MorgScene();
        Render(n, Up(P(-16.9f, -293.1f, 8f), 0.5f), Up(P(-21.5f, -288.5f, 8f), 1.45f), 50f);
    }

    private static void Shot18(int n) // from behind the cruisers, looking west down the street at both towers
    {
        MorgScene();
        Render(n, Up(P(-12.9f, -293.1f, 8f), 0.5f), Up(P(-21.5f, -289f, 8f), 1.5f), 50f);
    }

    private static void Shot19(int n) // from the north side, looking up past the fight at the south tower
    {
        MorgScene();
        Render(n, Up(P(-16.3f, -285.6f, 8f), 0.5f), Up(P(-22f, -289.8f, 8f), 1.5f), 50f);
    }

    private static void Shot14(int n) // side-on, low: orcs left, officers right, cruisers behind
    {
        CoverScene();
        Render(n, Up(P(-38.6f, -2.6f), 0.95f), Up(P(-38.6f, 5f), 0.8f), 40f);
    }

    private static void Shot15(int n) // three-quarter from the orcs' side, towards the officers and lights
    {
        CoverScene();
        Render(n, Up(P(-45.2f, 0.2f), 0.75f), Up(P(-38.2f, 5f), 0.85f), 40f);
    }

    private static void Shot16(int n) // three-quarter from the officers' side, over the cruiser's nose
    {
        CoverScene();
        Render(n, Up(P(-33.2f, 1.6f), 1.45f), Up(P(-40.6f, 5.1f), 0.95f), 42f);
    }

    // Horizontal direction from the scene toward the sun
    private static Vector3 SunToward()
    {
        Light sun = RenderSettings.sun;
        if (sun == null) foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        Vector3 d = sun != null ? -sun.transform.forward : Vector3.forward;
        d.y = 0f;
        log.AppendLine("  sun toward " + d.normalized);
        return d.normalized;
    }

    private static GameObject nightVolume;

    // Stronger bloom, a little more contrast and a vignette for the night stills (a scene-only
    // volume with its own profile: the project's profiles aren't touched)
    private static void NightLook()
    {
        if (nightVolume != null) return;
        nightVolume = new GameObject("StagedNightVolume");
        var v = nightVolume.AddComponent<UnityEngine.Rendering.Volume>();
        v.isGlobal = true;
        v.priority = 100f;
        var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(2.2f);
        bloom.threshold.Override(0.85f);
        bloom.scatter.Override(0.72f);
        var color = profile.Add<ColorAdjustments>(true);
        color.contrast.Override(18f);
        color.saturation.Override(15f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.32f);
        vig.smoothness.Override(0.5f);
        v.sharedProfile = profile;
    }

    private static NightLife nightLife;

    // The city's night look, which normally only runs in play mode: glowing windows and lamps,
    // headlights on the cop cars, and a red and blue glow from each light bar
    private static void Night()
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        if (nightLife == null)
        {
            nightLife = new GameObject("Night Life").AddComponent<NightLife>();
            typeof(NightLife).GetMethod("Awake", flags)?.Invoke(nightLife, null);
            try { typeof(NightLife).GetMethod("Start", flags)?.Invoke(nightLife, null); } catch (System.Exception e) { log.AppendLine("  night start: " + e.InnerException?.Message); }
        }
        typeof(NightLife).GetField("nextTick", flags)?.SetValue(nightLife, -1f);
        typeof(NightLife).GetField("lastNight", flags)?.SetValue(nightLife, -1f);
        typeof(NightLife).GetField("carScripts", flags)?.SetValue(nightLife, null);
        try { typeof(NightLife).GetMethod("Update", flags)?.Invoke(nightLife, null); } catch (System.Exception e) { log.AppendLine("  night update: " + e.InnerException?.Message); }
        log.AppendLine("  " + NightLife.Summary);

        // A darker, richer night: less fill light so the coloured lights carry the picture
        RenderSettings.ambientSkyColor *= 0.6f;
        RenderSettings.ambientEquatorColor *= 0.55f;
        RenderSettings.ambientGroundColor *= 0.5f;
        RenderSettings.ambientLight *= 0.55f;
        NightLook();

        // Glowing headlight lenses where the night headlights are, so they flare in the bloom
        Material head = typeof(NightLife).GetField("headMat", flags)?.GetValue(nightLife) as Material;
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type != LightType.Spot || l.transform.parent == null || l.transform.parent.name != "Night Headlights" || head == null) continue;
            if (l.transform.Find("Lens") != null) continue;
            l.intensity = 30f;
            var lens = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lens.name = "Lens";
            Object.DestroyImmediate(lens.GetComponent<Collider>());
            lens.transform.SetParent(l.transform, false);
            lens.transform.localScale = new Vector3(0.32f, 0.16f, 0.06f);
            lens.GetComponent<Renderer>().sharedMaterial = head;
            lens.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        int barCount = 0;
        // Light bars: a red and a blue glow on each, both lit for the still
        foreach (GameObject g in staged)
        {
            if (g == null || g.name != "StagedCarRig") continue;
            EnterCarScript e = g.GetComponentInChildren<EnterCarScript>(true);
            if (e == null || e.carLights == null) continue;
            Bounds b = new Bounds(e.carLights.transform.position, Vector3.zero);
            foreach (Renderer r in e.carLights.GetComponentsInChildren<Renderer>()) if (r.bounds.size.magnitude < 4f) b.Encapsulate(r.bounds);
            int k = (barCount++ % 2 == 0) ? -1 : 1;
            {
                var go = new GameObject(k < 0 ? "StagedRedGlow" : "StagedBlueGlow");
                go.transform.SetParent(g.transform, true);
                go.transform.position = b.center + Vector3.up * 0.4f;
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = k < 0 ? new Color(1f, 0.1f, 0.08f) : new Color(0.12f, 0.3f, 1f);
                l.intensity = 24f;
                l.range = 20f;
                l.shadows = LightShadows.None;
                l.renderMode = LightRenderMode.ForcePixel;
            }
        }
    }

    private static Vector3 P(float x, float z, float from = 0f) { var p = new Vector3(x, from, z); p.y = Ground(p); return p; }
    private static Vector3 D(float x, float z) => new Vector3(x, 0f, z).normalized;
    private static Vector3 Up(Vector3 p, float h) => p + Vector3.up * h;

    // Hero: two officers on the sidewalk by their cop car, light bar on, golden hour (Hannara street)
    private static void Shot0(int n)
    {
        Car(P(-30f, 2.2f), D(-1f, -0.35f), true);
        Officer(P(-32.4f, -0.5f), D(-1f, -0.45f), "HumanIdle_FBX", 0.4f, 0, false);
        Officer(P(-28.2f, -0.8f), D(-0.8f, -1f), "HumanPullingOut1h_002_FBX", 0.75f, 3, true);
        SetTime(0.4f);
        Render(n, Up(P(-38.5f, -2.6f), 1.15f), Up(P(-30.5f, 0.8f), 1.1f), 38f);
    }

    // Officers running in on a street fight, their car stopped behind them (Hannara street)
    private static void Shot1(int n)
    {
        Crime(spawner.streetFightPrefab, P(-52f, -0.5f), 0.4f, Vector3.zero);
        Officer(P(-46.8f, -0.2f), D(-1f, -0.1f), "HumanRun_FBX", 0.2f, 1, false);
        Officer(P(-44.6f, 1.8f), D(-1f, 0.05f), "HumanRun_FBX", 0.6f, 4, false);
        Car(P(-38.5f, 3.4f), D(-1f, -0.25f), true);
        SetTime(0.32f);
        Render(n, Up(P(-62.5f, 3.6f), 1.5f), Up(P(-48f, 0.3f), 1.0f), 42f);
    }

    // Stand-off at an armed robbery: three officers with pistols out, two cars behind them
    private static void Shot2(int n)
    {
        Crime(spawner.armedRobberyPrefab, P(207f, 134.8f), 0.35f, D(1f, 0f));
        Officer(P(215.2f, 132.4f), D(-1f, 0.1f), "HumanShooting1h_FBX", 0.15f, 0, true);
        Officer(P(216.0f, 134.9f), D(-1f, 0f), "HumanShooting1h_FBX", 0.3f, 2, true);
        Officer(P(215.4f, 137.3f), D(-1f, -0.1f), "HumanShooting1h_FBX", 0.45f, 5, true);
        Car(P(220.5f, 131.6f), D(-0.5f, 1f), true);
        Car(P(221.2f, 138.0f), D(-0.6f, -1f), true);
        SetTime(0.3f);
        Render(n, Up(P(218.5f, 128.9f), 1.5f), Up(P(210.5f, 135.6f), 1.1f), 46f);
    }

    // Drug deal bust on a street corner, late afternoon
    private static void Shot3(int n)
    {
        Crime(spawner.drugDealPrefab, P(209.5f, 54.2f), 0.8f, D(1f, -0.4f));
        Car(P(216.6f, 49.0f), D(-0.25f, 1f), true);
        Officer(P(213.8f, 51.6f), D(-1f, 0.5f), "HumanShooting1h_FBX", 0.3f, 5, true);
        Officer(P(214.2f, 54.8f), D(-1f, -0.1f), "HumanPullingOut1h_002_FBX", 0.8f, 2, true);
        SetTime(0.66f);
        Render(n, Up(P(204.5f, 47.0f), 1.3f), Up(P(212.5f, 52.4f), 1.2f), 45f);
    }

    // Bomb plant in the park: orcs guarding the bomb, officers moving in
    private static void Shot4(int n)
    {
        Vector3 c = Loc(spawner.bombPlantLocations, 4);
        Vector3 s = D(0.26f, 0.97f);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        Crime(spawner.bombPlantPrefab, c, 0.6f, -s);
        Officer(c + s * 9f + side * 1.2f, -s, "HumanShooting1h_FBX", 0.2f, 1, true);
        Officer(c + s * 10f - side * 1.6f, -s, "HumanShooting1h_FBX", 0.45f, 3, true);
        Car(c + s * 17f - side * 3.5f, -s + side * 0.4f, true);
        SetTime(0.35f);
        Render(n, Up(c + s * 15f + side * 4.5f, 1.7f), Up(c + s * 4.5f, 1.0f), 46f);
    }

    // Line-up outside the precinct: four officers and their cars, lights on
    private static void Shot5(int n)
    {
        Vector3 c = P(-106f, 24f);
        Vector3 s = D(0.26f, 0.97f);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        for (int i = 0; i < 4; i++)
            Officer(c + side * (i - 1.5f) * 1.4f + s * (i == 1 || i == 2 ? 0.4f : 0f), -s, i % 2 == 0 ? "HumanIdle_FBX" : "HumanPullingOut1h_002_FBX", 0.3f + i * 0.2f, i + 1, i % 2 == 1);
        Car(c + s * 3.5f + side * -4.5f, Quaternion.Euler(0f, -40f, 0f) * -s, true);
        Car(c + s * 3.5f + side * 4.5f, Quaternion.Euler(0f, 40f, 0f) * -s, true);
        SetTime(0.68f);
        Render(n, Up(c - s * 6.5f + Vector3.Cross(Vector3.up, s) * 1.8f, 1.3f), Up(c + s * 1.5f, 1.4f), 42f);
    }

    // Vandalism: an elf smashing an ATM as an officer arrives, cones out, car pulling up
    private static void Shot6(int n)
    {
        Vector3 c = Loc(spawner.vandalismLocations, 4);
        Vector3 s = D(0.97f, 0.26f);
        Vector3 side = Vector3.Cross(Vector3.up, s);
        Crime(spawner.vandalismPrefab, c, 0.5f, Vector3.zero);
        Officer(c + s * 4f + side * 1.5f, -s, "HumanPullingOut1h_002_FBX", 0.9f, 2, true);
        Officer(c + s * 5.5f - side * 0.5f, -s, "HumanShooting1h_FBX", 0.3f, 6, true);
        Car(c + s * 9f + side * 3f, -s, true);
        SetTime(0.5f);
        Render(n, Up(c - s * 4.5f + side * 5.5f, 1.6f), Up(c + s * 3f, 1f), 50f);
    }

    // Pursuit: three cop cars tearing down the street, lights on, golden hour (Hannara street)
    private static void Shot7(int n)
    {
        Car(P(-33f, 5.4f), D(1f, 0.04f), true);
        Car(P(-40.5f, 3.2f), D(1f, -0.03f), true);
        Car(P(-48.5f, 5.6f), D(1f, 0.02f), true);
        Officer(P(-30.5f, 9.4f), D(1f, 0.2f), "HumanRun_FBX", 0.35f, 4, false);
        SetTime(0.4f);
        Render(n, Up(P(-25.5f, 1.2f), 2.1f), Up(P(-39f, 4.6f), 0.6f), 40f);
    }

    // ------------------------------------------------------------------ helpers

    private static Vector3 Loc(GameObject[] locations, int i)
    {
        Vector3 p = locations[Mathf.Clamp(i, 0, locations.Length - 1)].transform.position;
        p.y = Ground(p);
        return p;
    }

    private static float Ground(Vector3 p)
    {
        float best = float.MaxValue, y = p.y;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(p.x, p.y + 2.5f, p.z), Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            bool mine = false;
            foreach (GameObject g in staged) if (g != null && h.transform.IsChildOf(g.transform)) { mine = true; break; }
            if (mine || h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    // The way along the street: the direction (and its opposite) with the most open space
    private static Vector3 StreetDir(Vector3 c)
    {
        Vector3 best = Vector3.forward; float most = -1f;
        for (int a = 0; a < 180; a += 15)
        {
            Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            float f = Free(c, d) + Free(c, -d);
            if (f > most) { most = f; best = d; }
        }
        // Face the longer side
        if (Free(c, -best) > Free(c, best)) best = -best;
        log.AppendLine($"  street at {c}: {best} free {Free(c, best):0} / {Free(c, -best):0}");
        return best;
    }

    private static float Free(Vector3 c, Vector3 d)
    {
        float f = 60f;
        foreach (RaycastHit h in Physics.RaycastAll(c + Vector3.up * 1.5f, d, 60f, ~0, QueryTriggerInteraction.Ignore))
            if (h.distance < f) f = h.distance;
        return f;
    }

    private static Transform officerTemplate;

    private static void Officer(Vector3 at, Vector3 facing, string clip, float t, int skin, bool gun)
    {
        GameObject prefab = Resources.Load<GameObject>("Multiplayer/NetworkPlayer");
        var holder = new GameObject("Holder");
        holder.SetActive(false);
        GameObject copy = Object.Instantiate(prefab, holder.transform);
        Animator anim = copy.GetComponentInChildren<Animator>(true);
        var root = new GameObject("StagedOfficer");
        Transform body = anim.transform;
        body.SetParent(root.transform, false);
        body.localPosition = Vector3.zero;
        body.localRotation = Quaternion.identity;
        Object.DestroyImmediate(holder);
        foreach (Transform tr in body.GetComponentsInChildren<Transform>(true))
            if (tr.name.StartsWith("WeaponHold"))
                tr.gameObject.SetActive(gun && tr.name == "WeaponHold_Gun");
        foreach (Collider c in body.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        Paint(body, 0);
        int[] shirts = { 1, 1, 3, 1, 2, 1 }, pants = { 2, 1, 2, 2, 1, 9 };
        var look = root.AddComponent<OfficerLookApplier>();
        look.Apply(skin % 7 | shirts[skin % shirts.Length] << 8 | pants[skin % pants.Length] << 16);
        at.y = Ground(at);
        facing.y = 0f;
        root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.normalized));
        staged.Add(root);

        if (officerClips == null)
        {
            officerClips = new Dictionary<string, AnimationClip>();
            foreach (AnimationClip c in anim.runtimeAnimatorController.animationClips) officerClips[c.name] = c;
        }
        if (officerClips.TryGetValue(clip, out AnimationClip a))
            poses.Add((anim.gameObject, a, t * a.length));
        else log.AppendLine("  no officer clip " + clip);
    }

    private static Material gunBlack;

    private static void Paint(Transform body, int skin)
    {
        foreach (Transform tr in body.GetComponentsInChildren<Transform>(true))
        {
            if (tr.name != "WeaponHold_Gun") continue;
            foreach (MeshRenderer r in tr.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] m = r.sharedMaterials;
                if (gunBlack == null && m.Length > 0 && m[0] != null)
                {
                    gunBlack = new Material(m[0]);
                    Color k = new Color(0.07f, 0.07f, 0.08f);
                    if (gunBlack.HasProperty("_BaseColor")) gunBlack.SetColor("_BaseColor", k);
                    if (gunBlack.HasProperty("_BaseMap")) gunBlack.SetTexture("_BaseMap", null);
                }
                for (int i = 0; i < m.Length; i++) m[i] = gunBlack;
                r.sharedMaterials = m;
            }
        }
        if (skin <= 0) return;
        Color tone = OfficerLook.Skins[skin % OfficerLook.Skins.Length];
        foreach (SkinnedMeshRenderer r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Material[] m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++)
                if (m[i] != null && m[i].name.Contains("Skin"))
                {
                    m[i] = new Material(m[i]);
                    if (m[i].HasProperty("_BaseColor")) m[i].SetColor("_BaseColor", tone);
                    if (m[i].HasProperty("_Color")) m[i].SetColor("_Color", tone);
                }
            r.sharedMaterials = m;
        }
    }

    // A copy of the player's cop car: its front faces `facing`, wheels on the ground
    private static void Car(Vector3 at, Vector3 facing, bool lights)
    {
        GameObject src = playerCar.car;
        bool was = src.activeSelf;
        src.SetActive(true);
        GameObject car = Object.Instantiate(src);
        src.SetActive(was);
        car.name = "StagedCar";
        foreach (Rigidbody rb in car.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
        foreach (Collider c in car.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        EnterCarScript e = car.GetComponentInChildren<EnterCarScript>(true);
        CarBodies cb = car.GetComponentInChildren<CarBodies>(true);
        if (cb != null)
        {
            var pink = typeof(CarBodies).GetMethod("BlackenPinkRims", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            GameObject body = carBody >= 0 && carBody < cb.cars.Length && cb.cars[carBody] != null ? cb.cars[carBody] : cb.defaultCar;
            foreach (GameObject b in cb.cars) if (b != null) b.SetActive(b == body);
            if (body != null) { body.SetActive(true); pink?.Invoke(null, new object[] { body, true }); }
            foreach (GameObject w in cb.wheels) if (w != null) { w.SetActive(true); pink?.Invoke(null, new object[] { w, false }); }
            log.AppendLine("  car body " + (body ? body.name : "-"));
        }
        if (e != null && e.carLights != null) e.carLights.SetActive(lights);
        foreach (TrailRenderer tr in car.GetComponentsInChildren<TrailRenderer>(true)) { tr.Clear(); tr.emitting = false; tr.enabled = false; }
        foreach (LineRenderer lr in car.GetComponentsInChildren<LineRenderer>(true)) lr.enabled = false;
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
            if (r.gameObject.activeInHierarchy && r.enabled && r.bounds.size.magnitude > 7f) { log.AppendLine("  car big renderer " + r.name + " " + r.bounds.size + " " + r.GetType().Name + " mat " + (r.sharedMaterial ? r.sharedMaterial.name : "-")); r.enabled = false; }
        foreach (Light l in car.GetComponentsInChildren<Light>(true)) { if (lights) l.enabled = true; l.shadows = LightShadows.None; }
        if (e != null && e.carLights != null)
            foreach (Renderer r in e.carLights.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; log.AppendLine("  light renderer " + r.name + " " + r.bounds.size + " mat " + (r.sharedMaterial ? r.sharedMaterial.name : "-")); }
        // Anything that's just for the player (map marker, prompts)
        foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Marker") || t.name.Contains("Canvas") || t.name.Contains("Prompt")) t.gameObject.SetActive(false);

        var rig = new GameObject("StagedCarRig");
        car.transform.SetParent(rig.transform, false);
        car.transform.localPosition = Vector3.zero;
        car.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // the model faces backwards
        float bottom = float.MaxValue;
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer) && r.enabled && r.gameObject.activeInHierarchy && r.bounds.size.magnitude < 8f && (e == null || e.carLights == null || !r.transform.IsChildOf(e.carLights.transform))) bottom = Mathf.Min(bottom, r.bounds.min.y);
        if (bottom < float.MaxValue) car.transform.localPosition = new Vector3(0f, -bottom, 0f);
        at.y = Ground(at);
        facing.y = 0f;
        rig.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.normalized));
        log.AppendLine($"  car at {at} lift {car.transform.localPosition.y:0.00}");
        staged.Add(rig);
    }

    // A crime prefab placed as the spawner does, every Animator posed, the map markers hidden
    private static void Crime(GameObject prefab, Vector3 at, float t, Vector3 facing)
    {
        if (prefab == null) return;
        Vector3 spawn = at; spawn.y = at.y; // the prefab's children are laid out from the spawn point
        GameObject crime = Object.Instantiate(prefab);
        crime.name = "StagedCrime";
        foreach (MonoBehaviour b in crime.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
        foreach (LineRenderer lr in crime.GetComponentsInChildren<LineRenderer>(true)) lr.enabled = false;
        foreach (TrailRenderer tr in crime.GetComponentsInChildren<TrailRenderer>(true)) tr.enabled = false;
        foreach (Renderer r in crime.GetComponentsInChildren<Renderer>(true))
            if (r.bounds.size.magnitude > 8f && !(r is SkinnedMeshRenderer)) r.enabled = false;
        foreach (Transform tr in crime.GetComponentsInChildren<Transform>(true))
            if (tr.name.Contains("GodRay") || tr.name.Contains("MapMarker") || tr.name.Contains("Particle System") || tr.name == "Explosion" || tr.name.Contains("Canvas"))
                tr.gameObject.SetActive(false);
        crime.transform.position = at + Vector3.up * 10f;
        staged.Add(crime);
        // Drop each character onto the ground, facing the officers if asked
        foreach (Animator a in crime.GetComponentsInChildren<Animator>())
        {
            if (a.runtimeAnimatorController == null || a.GetComponentInParent<Animator>() != a && a.transform.parent.GetComponentInParent<Animator>() != null) continue;
            Transform who = a.transform.parent != crime.transform && a.transform.parent != null ? a.transform.parent : a.transform;
            if (a.name.StartsWith("Drone")) { a.gameObject.SetActive(false); continue; }
            Vector3 p = who.position; p.y = at.y + 4f; who.position = p;
            p.y = Ground(p); who.position = p;
            if (facing != Vector3.zero)
                who.rotation = Quaternion.LookRotation(facing) * Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f) * Quaternion.Inverse(Quaternion.Euler(0f, a.transform.localEulerAngles.y, 0f));
            AnimationClip[] clips = a.runtimeAnimatorController.animationClips;
            AnimationClip pick = clips[0];
            foreach (AnimationClip c in clips)
                if (c.name.Contains("Throw") || c.name.Contains("Punch") || c.name.Contains("Shooting") || c.name.Contains("AtmSmash") || c.name.Contains("Smash") || c.name.Contains("Spray")) { pick = c; break; }
            poses.Add((a.gameObject, pick, t * pick.length));
            log.AppendLine($"  {a.name} pose {pick.name} at {who.position}");
        }
        // Props (ATM, bomb) on the ground too
        foreach (Transform tr in crime.transform)
            if (tr.GetComponentInChildren<Animator>() == null && tr.gameObject.activeSelf)
            {
                Vector3 p = tr.position; p.y = at.y + 4f; tr.position = p;
                float g = Ground(p);
                Renderer rr = tr.GetComponentInChildren<Renderer>();
                float lift = rr != null ? tr.position.y - rr.bounds.min.y : 0f;
                p.y = g + lift; tr.position = p;
            }
    }

    private static void SetTime(float t)
    {
        if (lighting == null) return;
        lighting.TimeOfDay = t;
        var m = typeof(LightingManager).GetMethod("UpdateLighting", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        m?.Invoke(lighting, new object[] { t });
        var s = typeof(LightingManager).GetMethod("UpdateStreetLights", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        s?.Invoke(lighting, new object[] { t });
    }

    private static void Render(int n, Vector3 from, Vector3 to, float fov)
    {
        Physics.SyncTransforms();
        AnimationMode.StartAnimationMode();
        AnimationMode.BeginSampling();
        foreach (var p in poses)
            if (p.go != null) AnimationMode.SampleAnimationClip(p.go, p.clip, p.t);
        AnimationMode.EndSampling();
        afterPose?.Invoke(); afterPose = null;
        if (reframe != null) { (from, to) = reframe(); reframe = null; log.AppendLine("  reframed " + from + " -> " + to); }

        var go = new GameObject("StagedCam");
        Camera cam = go.AddComponent<Camera>();
        Camera main = null;
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.CompareTag("MainCamera") && c != cam) { main = c; break; }
        if (main != null) { cam.cullingMask = main.cullingMask; log.AppendLine("  culling from " + main.name + " " + main.cullingMask); }
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 1500f;
        cam.useOcclusionCulling = false;
        cam.allowMSAA = true;
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        if (isolate) { cam.cullingMask = 1 << 31; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0f, 0f, 0f, 0f); data.renderPostProcessing = false; }
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, isolate ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        System.IO.File.WriteAllBytes($"Logs/Staged/shot{n}.png", tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        if (System.Environment.GetEnvironmentVariable("STAGED_TOP") == "1")
        {
            cam.orthographic = true;
            cam.orthographicSize = 22f;
            go.transform.SetPositionAndRotation(new Vector3(to.x, to.y + 80f, to.z), Quaternion.Euler(90f, 0f, 0f));
            var rt2 = new RenderTexture(900, 900, 24);
            cam.targetTexture = rt2;
            cam.Render();
            RenderTexture.active = rt2;
            var t2 = new Texture2D(900, 900, TextureFormat.RGB24, false);
            t2.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
            System.IO.File.WriteAllBytes($"Logs/Staged/shot{n}_top.png", t2.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt2);
        }
        Object.DestroyImmediate(go);
        AnimationMode.StopAnimationMode();
        log.AppendLine($"shot{n} from {from} to {to}");
    }

    private static void Clear()
    {
        foreach (GameObject g in staged) if (g != null) Object.DestroyImmediate(g);
        staged.Clear();
        poses.Clear();
    }
}
