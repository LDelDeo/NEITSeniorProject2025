using System.Collections;
using UnityEngine;

/// <summary>
/// Turns a player object off for one frame and back on. That rebuilds Netcode's position smoothing
/// (NetworkTransform), which could come out of a spawn or a long teleport in a state that kept
/// nudging the player's height, so a teammate bobbed up and down while standing still.
/// Runs from its own hidden object, because a coroutine on the player itself would stop when the
/// player is turned off.
/// </summary>
public class NetworkPlayerReset : MonoBehaviour
{
    private static NetworkPlayerReset runner;

    public static void Toggle(GameObject target)
    {
        if (target == null)
            return;
        if (runner == null)
        {
            var go = new GameObject("NetworkPlayerReset");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            runner = go.AddComponent<NetworkPlayerReset>();
        }
        runner.StartCoroutine(runner.Run(target));
    }

    private IEnumerator Run(GameObject target)
    {
        target.SetActive(false);
        yield return null;
        if (target != null)
            target.SetActive(true);
    }
}
