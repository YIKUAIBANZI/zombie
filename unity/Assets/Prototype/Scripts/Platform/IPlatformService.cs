namespace TownProto.Platform
{
    /// <summary>
    /// 平台接口（Steam 以后接在这里）。原型阶段只用离线实现，不连 Steam，不需要 App ID。
    ///
    /// 接 Steam 时的打算（还没做，见 docs/prototype/README.md）：
    /// - 用 Steamworks.NET 实现 SteamPlatformService：SteamAPI.Init、玩家名、好友邀请、Lobby。
    /// - 联机传输换成 FishNet 的 FishySteamworks（走 Steam 中继，不用对方开端口）。
    /// - 真 App ID 要先在 Steamworks 后台注册（付费、要你本人操作），之前一律用离线实现。
    /// </summary>
    public interface IPlatformService
    {
        bool IsAvailable { get; }
        string LocalPlayerName { get; }
        /// <summary>邀请好友进房间。离线实现里什么都不做，返回 false。</summary>
        bool InviteFriends();
    }

    public class OfflinePlatformService : IPlatformService
    {
        public bool IsAvailable => true;
        public string LocalPlayerName => System.Environment.UserName;
        public bool InviteFriends() => false;
    }

    public static class PlatformServices
    {
        static IPlatformService _current;
        public static IPlatformService Current => _current ??= new OfflinePlatformService();
        public static void Set(IPlatformService service) => _current = service;
    }
}
