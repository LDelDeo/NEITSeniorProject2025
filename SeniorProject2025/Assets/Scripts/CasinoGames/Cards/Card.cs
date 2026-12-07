[System.Serializable]
public struct Card
{
    public int value;     // 1 = A, 11 = J, 12 = Q, 13 = K
    public string suit;

    public Card(int value, string suit)
    {
        this.value = value;
        this.suit = suit;
    }

    // Matches the card prefab names in Resources/Cards/Sprites (e.g. Card_A_Hearts)
    public string FaceName => FaceNameFor(value);

    public static string FaceNameFor(int value)
    {
        return value switch
        {
            1 => "A",
            11 => "J",
            12 => "Q",
            13 => "K",
            _ => value.ToString()
        };
    }

    public override string ToString()
    {
        return $"{FaceName} of {suit}";
    }
}
