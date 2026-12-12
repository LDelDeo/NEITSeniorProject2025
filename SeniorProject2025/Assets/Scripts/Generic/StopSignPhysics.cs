using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Stop signs had no collider at all, so cars and people went straight through them. Like the
/// benches and fire hydrants, each one now gets a box collider and a light Rigidbody when the city
/// loads, so you can run into one and send it flying. It sleeps until something hits it, so it
/// stands still until then. A clang plays on a hard hit (Resources/SFX/SignHit if it exists).
/// </summary>
public class StopSignPhysics : MonoBehaviour
{
    private const float Mass = 1.5f;
    private static AudioClip clang;
    private static bool clangLoaded;
    private float lastClang = -9f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => Setup(scene);
        Setup(SceneManager.GetActiveScene());
    }

    private static void Setup(Scene scene)
    {
        if (scene.name != MultiplayerSession.GameScene)
            return;
        int count = 0, gates = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("GateFence"))
                {
                    gates += SolidGate(t);
                    continue;
                }
                if (!t.name.StartsWith("StopSign") || t.GetComponent<Rigidbody>() != null || t.GetComponentInParent<Rigidbody>() != null)
                    continue;
                if (Make(t))
                    count++;
            }
        Debug.Log("[StopSignPhysics] " + count + " stop signs can be knocked over, " + gates + " gate pieces made solid");
    }

    // The gates (like the one outside the lone house in the corner of the map) were drawn with no
    // collider, so you walked and drove straight through them: give every piece a box collider
    private static int SolidGate(Transform gate)
    {
        int made = 0;
        foreach (MeshFilter f in gate.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null || f.GetComponent<Collider>() != null)
                continue;
            // A box around the piece (the model's mesh isn't readable, so a mesh collider can't be
            // built for it in a build)
            BoxCollider box = f.gameObject.AddComponent<BoxCollider>();
            box.center = f.sharedMesh.bounds.center;
            box.size = f.sharedMesh.bounds.size;
            made++;
        }
        return made;
    }

    private static bool Make(Transform sign)
    {
        // The box around everything the sign draws, in the sign's own space
        Renderer[] renderers = sign.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return false;
        Bounds world = renderers[0].bounds;
        foreach (Renderer r in renderers)
            world.Encapsulate(r.bounds);
        if (world.size.y < 0.3f)
            return false;

        foreach (Collider c in sign.GetComponentsInChildren<Collider>(true))
            Destroy(c); // anything partial it had

        BoxCollider box = sign.gameObject.AddComponent<BoxCollider>();
        Vector3 center = sign.InverseTransformPoint(world.center);
        Vector3 size = sign.InverseTransformVector(world.size);
        size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        // A hair off the ground, so it doesn't start pushed into the sidewalk and jump
        Vector3 lift = sign.InverseTransformVector(Vector3.up * 0.03f);
        box.center = center + lift * 0.5f;
        box.size = size - new Vector3(Mathf.Abs(lift.x), Mathf.Abs(lift.y), Mathf.Abs(lift.z));

        Rigidbody rb = sign.gameObject.AddComponent<Rigidbody>();
        rb.mass = Mass;
        rb.interpolation = RigidbodyInterpolation.None;
        // Bottom-heavy (the post's foot), so a light bump rocks it instead of tipping it
        rb.centerOfMass = sign.InverseTransformPoint(new Vector3(world.center.x, world.min.y + world.size.y * 0.2f, world.center.z));
        rb.Sleep();
        sign.gameObject.AddComponent<StopSignPhysics>();
        return true;
    }

    private void OnCollisionEnter(Collision c)
    {
        if (c.relativeVelocity.magnitude < 3f || Time.time - lastClang < 0.5f)
            return;
        lastClang = Time.time;
        if (!clangLoaded)
        {
            clangLoaded = true;
            clang = Juice.Sfx("SignHit");
        }
        if (clang == null)
            return;
        // Like PlayClipAtPoint, but at the top priority so the city's background sounds can't drown it
        var go = new GameObject("SignHit");
        go.transform.position = transform.position;
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = clang;
        a.volume = 0.9f;
        a.spatialBlend = 1f;
        a.minDistance = 4f;
        a.priority = 0;
        a.Play();
        Destroy(go, clang.length + 0.1f);
    }
}
