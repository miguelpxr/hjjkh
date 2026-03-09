using BattleTanks_Backend.Data;
using BattleTanks_Backend.Models;
using BattleTanks_Backend.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StackExchange.Profiling;

[Microsoft.AspNetCore.Authorization.Authorize]
public class GameHub : Hub
{
    private readonly BattleTanksDbContext _db;
    private readonly MqttGameService _mqttService;
    private readonly RedisEventStore _redis;
    private readonly RedisCacheService _cache;

    private readonly ILogger<GameHub> _logger;

    public GameHub(
        BattleTanksDbContext db,
        MqttGameService mqttService,
        RedisEventStore redis,
        RedisCacheService cache,
        ILogger<GameHub> logger)
    {
        _db = db;
        _mqttService = mqttService;
        _redis = redis;
        _cache = cache;
        _logger = logger;

    }

    public async Task JoinRoomGroup(string roomId)
    {
        using var step = MiniProfiler.Current.Step("GameHub.JoinRoomGroup");

        await Groups.AddToGroupAsync(Context.ConnectionId, roomId);

        var playerId = GetPlayerId();
        if (playerId != null)
        {
            using (MiniProfiler.Current.Step("Redis: AddPlayerToRoom"))
                await _cache.AddPlayerToRoomAsync(roomId, playerId);

            var player = await _db.Players.FindAsync(Guid.Parse(playerId));
            var playerName = player?.Name ?? playerId;

            var room = await _db.GameSessions.FirstOrDefaultAsync(r => r.Id.ToString() == roomId);

            if (room != null && !room.ConnectedPlayers.Contains(playerId))
            {
                room.ConnectedPlayers.Add(playerId);
                _db.Entry(room).Property(r => r.ConnectedPlayers).IsModified = true;
                await _db.SaveChangesAsync();
            }
            var spawnIndex = room != null ? room.ConnectedPlayers.IndexOf(playerId) : 0;
            if (spawnIndex < 0) spawnIndex = 0;

            _logger.LogInformation("[GameHub] assignedSpawnIndex → player={PlayerId} index={Index} connectedPlayers={Players}",
                playerId,
                spawnIndex,
                string.Join(", ", room?.ConnectedPlayers ?? new List<string>()));
            


            await Clients.Caller.SendAsync("assignedSpawnIndex", spawnIndex);

            await Clients.OthersInGroup(roomId).SendAsync("playerJoined", new
            {
                PlayerId = playerId,
                PlayerName = playerName,
                SpawnIndex = spawnIndex,
            });
        }

        try
        {
            using (MiniProfiler.Current.Step("Redis: GetChatHistory"))
            {
                var chatHistory = await _redis.GetChatHistoryAsync(roomId, 50);
                await Clients.Caller.SendAsync("ReceiveChatHistory", chatHistory);
            }
        }
        catch (Exception ex)
        {
            _ = ex.Message;
        }
    }

    public async Task LeaveRoomGroup(string roomId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, roomId);

        var playerId = GetPlayerId();
        if (playerId != null)
            await _cache.RemovePlayerFromRoomAsync(roomId, playerId);
    }

    public async Task PlayerMove(string roomId, PlayerMoveEvent move)
    {
        string playerName = move.playerName;
        if (string.IsNullOrEmpty(playerName))
        {
            var pid = GetPlayerId();
            if (pid != null)
            {
                var player = await _db.Players.FindAsync(Guid.Parse(pid));
                playerName = player?.Name ?? pid;
            }
        }

        var enriched = move with { playerName = playerName };
        await Clients.OthersInGroup(roomId).SendAsync("playerMoved", enriched);
    }

    public async Task BulletFired(string roomId, BulletFiredEvent bullet)
    {
        await Clients.OthersInGroup(roomId).SendAsync("bulletFired", bullet);
    }

    public async Task BulletHit(string roomId, BulletHitEvent hit)
    {
        await Clients.Group(roomId).SendAsync("bulletHit", hit);
    }

    public async Task TileDestroyed(string roomId, TileDestroyedEvent tile)
    {
        await Clients.OthersInGroup(roomId).SendAsync("tileDestroyed", tile);
    }

    public async Task SendChatMessage(string roomId, ChatMessage msg)
    {
        using var step = MiniProfiler.Current.Step("GameHub.SendChatMessage");

        await Task.WhenAll(
            Clients.Group(roomId).SendAsync("chatMessage", msg),
            _redis.StoreChatMessageAsync(roomId, msg)
        );
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var playerId = GetPlayerId();

        if (!string.IsNullOrEmpty(playerId))
        {
            using var step = MiniProfiler.Current.Step("GameHub.OnDisconnected DB");

            var room = await _db.GameSessions
                .FirstOrDefaultAsync(r => r.ConnectedPlayers.Contains(playerId));

            if (room != null)
            {
                room.ConnectedPlayers.Remove(playerId);
                _db.Entry(room).Property(r => r.ConnectedPlayers).IsModified = true;

                if (room.ConnectedPlayers.Count < 2)
                    room.State = GameSessionState.Waiting;

                await _db.SaveChangesAsync();

                await _cache.RemovePlayerFromRoomAsync(room.Id.ToString(), playerId);
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task TriggerPowerUp(string roomId, string type, double x, double y)
    {
        using var step = MiniProfiler.Current.Step("GameHub.TriggerPowerUp");

        var powerUp = new PowerUpEvent(
            Type: type,
            X: x,
            Y: y,
            Id: Guid.NewGuid().ToString(),
            Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        );

        await _mqttService.PublishPowerUpAsync(roomId, powerUp);
    }

    public async Task TriggerCollision(
        string roomId,
        string player1Id,
        string player2Id,
        double x,
        double y,
        int damage)
    {
        using var step = MiniProfiler.Current.Step("GameHub.TriggerCollision");

        var collision = new CollisionEvent(
            Player1Id: player1Id,
            Player2Id: player2Id,
            X: x,
            Y: y,
            Damage: damage,
            Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        );

        await _mqttService.PublishCollisionAsync(roomId, collision);
    }

    public async Task EndGame(
        string roomId,
        string winnerId,
        string winnerName,
        int finalScore,
        List<PlayerResult> results)
    {
        var gameEnd = new GameEndEvent(
            WinnerId: winnerId,
            WinnerName: winnerName,
            FinalScore: finalScore,
            Results: results,
            Timestamp: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        );

        await _mqttService.PublishGameEndAsync(roomId, gameEnd);
    }

    private string? GetPlayerId() =>
        Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
}