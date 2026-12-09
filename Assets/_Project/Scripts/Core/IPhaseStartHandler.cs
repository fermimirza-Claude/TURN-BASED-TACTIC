using System.Collections;

namespace TurnBasedTactics.Core
{
    /// <summary>
    /// Sesuatu yang harus diproses di awal setiap fase SEBELUM faksi itu boleh beraksi:
    /// status effect (Burn, Stun), hazard tile, turret otomatis, umur objek pasang.
    /// TurnSystem menunggu semua handler selesai (coroutine) lalu memanggil OnPhaseStartResolved.
    /// </summary>
    public interface IPhaseStartHandler
    {
        IEnumerator OnPhaseStart(TurnPhase phase);
    }
}
