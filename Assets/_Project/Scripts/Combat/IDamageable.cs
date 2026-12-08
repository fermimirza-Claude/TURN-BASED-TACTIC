namespace TurnBasedTactics.Combat
{
    /// <summary>
    /// Apa pun yang bisa menerima damage (unit, bagian tubuh, dinding Bulwark).
    /// Menerima DamageInfo lengkap (jenis damage + penyerang) supaya kelas/skill bisa bereaksi
    /// (Return Fire, Sneak Attack, Armor Break, dsb.) tanpa sistem penembak tahu detailnya.
    /// </summary>
    public interface IDamageable
    {
        void TakeDamage(DamageInfo info);
    }
}
