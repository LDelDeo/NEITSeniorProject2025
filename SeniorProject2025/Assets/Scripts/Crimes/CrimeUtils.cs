using UnityEngine;

// Small helpers shared by the crime scripts
public static class CrimeUtils
{
    public static bool AnyAlive(GameObject[] enemies)
    {
        foreach (GameObject enemy in enemies)
        {
            if (enemy != null)
                return true;
        }
        return false;
    }

    public static void IncrementTier1Completed()
    {
        int current = GameSave.GetInt("Tier1CrimesCompleted", 0);
        GameSave.SetInt("Tier1CrimesCompleted", current + 1);
        GameSave.Save();
    }
}
