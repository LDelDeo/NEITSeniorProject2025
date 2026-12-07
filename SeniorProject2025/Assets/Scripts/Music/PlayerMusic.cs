using UnityEngine;

// Switches music/ambiance and shows the district name when the player crosses into a new area
public class PlayerMusic : MonoBehaviour
{
    public MusicManager musicManager;

    public bool isInSuburbs = false;
    public bool isInRich = false;
    public bool isInHood = false;
    public bool isInIndustrial = false;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("suburbsTrigger") && !isInSuburbs)
        {
            EnterDistrict(musicManager.suburbs, musicManager.suburbsSFX, "Hannara");
            isInSuburbs = true;
        }
        else if (other.CompareTag("richTrigger") && !isInRich)
        {
            EnterDistrict(musicManager.rich, musicManager.richSFX, "Morgatelis");
            isInRich = true;
        }
        else if (other.CompareTag("hoodTrigger") && !isInHood)
        {
            EnterDistrict(musicManager.hood, musicManager.hoodSFX, "DelDedria");
            isInHood = true;
        }
        else if (other.CompareTag("industrialTrigger") && !isInIndustrial)
        {
            EnterDistrict(musicManager.industrial, musicManager.industrialSFX, "Colezaria");
            isInIndustrial = true;
        }
    }

    private void EnterDistrict(AudioClip music, AudioClip ambiance, string districtName)
    {
        musicManager.PlayMusic(music, districtName);
        musicManager.PlayAmbiance(ambiance);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("suburbsTrigger"))
            isInSuburbs = false;
        else if (other.CompareTag("richTrigger"))
            isInRich = false;
        else if (other.CompareTag("hoodTrigger"))
            isInHood = false;
        else if (other.CompareTag("industrialTrigger"))
            isInIndustrial = false;
    }
}
