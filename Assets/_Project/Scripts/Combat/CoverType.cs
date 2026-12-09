namespace TurnBasedTactics.Combat
{
    /// <summary>Tingkat perlindungan yang diberikan obstacle kepada unit di tile sebelahnya.</summary>
    public enum CoverType
    {
        None = 0,
        Half = 1, // setinggi pinggang: kaki terlindung, badan & kepala masih terlihat dari jauh
        Full = 2  // setinggi badan/lebih: menghalangi seluruh tubuh
    }
}
