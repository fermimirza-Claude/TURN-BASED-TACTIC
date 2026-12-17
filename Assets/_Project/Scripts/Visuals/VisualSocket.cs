namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Titik tempel aksesori pada model unit. Nama transform di FBX: "Socket_Head", "Socket_Back",
    /// "Socket_Weapon", "Socket_Legs" (lihat Docs/BlenderToUnity_Guide.md). Bila tidak ada, controller
    /// mencari tulang Mixamo (mixamorig:Head, mixamorig:Spine2, mixamorig:RightHand, mixamorig:Hips).
    /// </summary>
    public enum VisualSocket
    {
        Head = 0,
        Back = 1,
        Weapon = 2,
        Legs = 3
    }

    public static class VisualSockets
    {
        public const int Count = 4;

        private static readonly string[] socketNames = { "Socket_Head", "Socket_Back", "Socket_Weapon", "Socket_Legs" };
        private static readonly string[] mixamoNames = { "mixamorig:Head", "mixamorig:Spine2", "mixamorig:RightHand", "mixamorig:Hips" };

        public static string SocketName(VisualSocket socket) => socketNames[(int)socket];
        public static string MixamoBoneName(VisualSocket socket) => mixamoNames[(int)socket];
    }
}
