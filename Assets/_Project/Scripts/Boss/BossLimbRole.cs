namespace TurnBasedTactics.Boss
{
    /// <summary>
    /// Fungsi organ boss. Menentukan efek saat organ HANCUR (lihat BossAnatomy.HandleLimbDestroyed):
    ///   Core       : karapas pelindung pecah → semua damage ke organ lain diteruskan lebih besar ke HP inti.
    ///   Crown      : mahkota psionik (sensor) → spread tembakan boss membesar.
    ///   AcidCannon : meriam asam → senjata utama boss mati.
    ///   Claw       : cakar → sapuan melee ke prajurit yang menempel di awal fase musuh berhenti.
    ///   SpawnSac   : kantung telur → berhenti menetaskan Crabman kecil tiap N giliran.
    /// </summary>
    public enum BossLimbRole
    {
        Core = 0,
        Crown = 1,
        AcidCannon = 2,
        Claw = 3,
        SpawnSac = 4
    }
}
