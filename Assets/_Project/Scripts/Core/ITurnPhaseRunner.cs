using System.Collections;

namespace TurnBasedTactics.Core
{
    /// <summary>
    /// Sesuatu yang menjalankan satu fase giliran (mis. AI musuh). TurnSystem hanya tahu interface ini,
    /// bukan kelas AI-nya (Dependency Inversion): AI bisa diganti tanpa menyentuh TurnSystem.
    /// </summary>
    public interface ITurnPhaseRunner
    {
        /// <summary>Coroutine fase; TurnSystem menunggu sampai selesai lalu lanjut ke fase berikutnya.</summary>
        IEnumerator RunPhase();
    }
}
