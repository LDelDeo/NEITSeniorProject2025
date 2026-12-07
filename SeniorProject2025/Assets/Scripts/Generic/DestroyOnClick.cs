using UnityEngine;

public class DestroyOnClick : MonoBehaviour
{
    private FPShooting fPShooting;
    private FPController fPController;
    private CrimeCompletion crimeCompletion;

    void Start()
    {
        fPShooting = FindFirstObjectByType<FPShooting>();
        fPController = FindFirstObjectByType<FPController>();
        crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
    }

    public void DestroyOnButtonClick()
    {
        GameObject[] crimeCompleteScreens = GameObject.FindGameObjectsWithTag("CrimeCompletionScreen");
        int activeScreenCount = 0;

        foreach (GameObject screen in crimeCompleteScreens)
        {
            if (screen.activeInHierarchy)
            {
                activeScreenCount++;
                if (activeScreenCount > 1)
                    break;
            }
        }

        if (activeScreenCount <= 1)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            fPShooting.enabled = true;
            fPController.enabled = true;

            // Use the HUD reference from CrimeCompletion: FindWithTag can't find it while it's hidden
            if (crimeCompletion != null && crimeCompletion.playerHUD != null)
                crimeCompletion.playerHUD.SetActive(true);
        }

        Destroy(gameObject);
    }
}
