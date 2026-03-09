using StackExchange.Redis;
using System.Text.Json;
using BattleTanks_Backend.Models;

namespace BattleTanks_Backend.Services;

public class RedisCacheService
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisCacheService> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly TimeSpan SessionTtl = TimeSpan.FromMinutes(120);
    private static readonly TimeSpan RankingTtl  = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RoomOnlineTtl = TimeSpan.FromHours(2);

    public RedisCacheService(IConnectionMultiplexer redis, ILogger<RedisCacheService> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task StoreSessionAsync(string jti, Guid playerId, TimeSpan? ttl = null)
    {
        var key = $"session:{jti}";
        await _db.StringSetAsync(key, playerId.ToString(), ttl ?? SessionTtl);
        _logger.LogInformation("[Redis] Sesión almacenada: {Key}", key);
    }
    public async Task<Guid?> ValidateSessionAsync(string jti)
    {
        var key = $"session:{jti}";
        var value = await _db.StringGetAsync(key);

        if (value.IsNullOrEmpty)
        {
            _logger.LogWarning("[Redis] Sesión no encontrada o expirada: {Key}", key);
            return null;
        }

        return Guid.TryParse((string?)value, out var id) ? id : null;
    }
    public async Task RevokeSessionAsync(string jti)
    {
        await _db.KeyDeleteAsync($"session:{jti}");
        _logger.LogInformation("[Redis] Sesión revocada: session:{JTI}", jti);
    }
    public async Task UpdateRankingAsync(Guid playerId, string playerName, double totalScore)
    {
        const string rankingKey = "ranking:global";
        const string namesKey   = "ranking:names";

        await _db.SortedSetAddAsync(rankingKey, playerId.ToString(), totalScore);

        await _db.HashSetAsync(namesKey, playerId.ToString(), playerName);

        _logger.LogInformation("[Redis] Ranking actualizado: {Player} -> {Score}", playerName, totalScore);
    }


    public async Task<List<RankEntry>> GetTop10Async()
    {
        const string rankingKey = "ranking:global";
        const string namesKey   = "ranking:names";

        var entries = await _db.SortedSetRangeByRankWithScoresAsync(
            rankingKey,
            start: 0,
            stop: 9,
            order: Order.Descending
        );

        var result = new List<RankEntry>();
        int position = 1;

        foreach (var entry in entries)
        {
            var name = await _db.HashGetAsync(namesKey, entry.Element.ToString());
            result.Add(new RankEntry(
                Position: position++,
                PlayerId: entry.Element.ToString(),
                PlayerName: name.IsNullOrEmpty ? "Unknown" : name.ToString(),
                Score: (int)entry.Score
            ));
        }

        _logger.LogInformation("[Redis] Top10 servido desde caché: {Count} entradas", result.Count);
        return result;
    }

    public async Task RefreshRankingFromDbAsync(List<(Guid Id, string Name, int Score)> players)
    {
        const string rankingKey = "ranking:global";
        const string namesKey   = "ranking:names";

        var batch = _db.CreateBatch();

        foreach (var (id, name, score) in players)
        {
            _ = batch.SortedSetAddAsync(rankingKey, id.ToString(), score);
            _ = batch.HashSetAsync(namesKey, id.ToString(), name);
        }

        batch.Execute();
        _logger.LogInformation("[Redis] Ranking reconstruido con {Count} jugadores", players.Count);
    }

    public async Task AddPlayerToRoomAsync(string roomId, string playerId)
    {
        var key = $"room:{roomId}:online";
        await _db.SetAddAsync(key, playerId);
        await _db.KeyExpireAsync(key, RoomOnlineTtl);
        _logger.LogInformation("[Redis] Jugador {Player} conectado a sala {Room}", playerId, roomId);
    }

    public async Task RemovePlayerFromRoomAsync(string roomId, string playerId)
    {
        var key = $"room:{roomId}:online";
        await _db.SetRemoveAsync(key, playerId);
        _logger.LogInformation("[Redis] Jugador {Player} desconectado de sala {Room}", playerId, roomId);
    }

    public async Task<long> GetOnlineCountAsync(string roomId)
    {
        return await _db.SetLengthAsync($"room:{roomId}:online");
    }

    public async Task<List<string>> GetOnlinePlayersAsync(string roomId)
    {
        var members = await _db.SetMembersAsync($"room:{roomId}:online");
        return members.Select(m => m.ToString()).ToList();
    }

    public async Task SetRoomStateAsync(string roomId, string map, int state, int playerCount)
    {
        var key = $"roomstate:{roomId}";
        await _db.HashSetAsync(key, new HashEntry[]
        {
            new("map",         map),
            new("state",       state.ToString()),
            new("playerCount", playerCount.ToString()),
            new("updatedAt",   DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        });
        await _db.KeyExpireAsync(key, TimeSpan.FromHours(6));
    }

    public async Task<RoomState?> GetRoomStateAsync(string roomId)
    {
        var key = $"roomstate:{roomId}";
        var hash = await _db.HashGetAllAsync(key);

        if (hash.Length == 0) return null;

        var dict = hash.ToDictionary(h => h.Name.ToString(), h => h.Value.ToString());
        return new RoomState(
            Map: dict.GetValueOrDefault("map", ""),
            State: int.TryParse(dict.GetValueOrDefault("state"), out var s) ? s : 0,
            PlayerCount: int.TryParse(dict.GetValueOrDefault("playerCount"), out var pc) ? pc : 0
        );
    }
}

public record RankEntry(int Position, string PlayerId, string PlayerName, int Score);
public record RoomState(string Map, int State, int PlayerCount);