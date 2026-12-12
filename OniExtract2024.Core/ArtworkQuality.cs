namespace OniExtract2024
{
    /// <summary>
    /// An artwork's quality as the game shows it, from its <c>ArtableStatuses.ArtableStatusType</c>
    /// name: the three looks a finished sculpture or painting can have. A stage still awaiting art
    /// has none.
    /// </summary>
    public static class ArtworkQuality
    {
        public static string ForStatus(string statusType)
        {
            switch (statusType)
            {
                case "LookingUgly": return "Bad";
                case "LookingOkay": return "Okay";
                case "LookingGreat": return "Great";
                default: return null;
            }
        }
    }
}
