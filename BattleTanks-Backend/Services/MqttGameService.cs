using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using System.Text.Json;

namespace BattleTanks_Backend.Services;

public class MqttGameService : IAsyncDisposable
{
    private IMqttClient? _client;
    private MqttClientOptions? _options;
    private readonly ILogger<MqttGameService> _logger;
    private readonly RedisEventStore _redis;
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public MqttGameService(ILogger<MqttGameService> logger, RedisEventStore redis)
    {
        _logger = logger;
        _redis = redis;
    }

    public async Task ConnectAsync()
    {
        await _connectLock.WaitAsync();
        try
        {
            var factory = new MqttFactory();
            _client = factory.CreateMqttClient();

            _options = new MqttClientOptionsBuilder()
                .WithTcpServer("localhost", 1883)
                .WithClientId($"BattleTanks_Backend_{Guid.NewGuid()}")
                .WithCleanSession()
                .Build();

            // Handler de desconexión inesperada, reconecta automáticamente
            _client.DisconnectedAsync += async e =>
            {
                if (e.ClientWasConnected)
                {
                    _logger.LogWarning("[MQTT] Desconectado inesperadamente. Reconectando en 5s...");
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    await TryReconnectAsync();
                }
            };

            await _client.ConnectAsync(_options, CancellationToken.None);
            _logger.LogInformation("[MQTT] Conectado exitosamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] Error conectando");
            throw;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task TryReconnectAsync()
    {
        if (_client == null || _options == null) return;

        const int maxRetries = 5;
        for (int i = 1; i <= maxRetries; i++)
        {
            try
            {
                await _connectLock.WaitAsync();
                try
                {
                    if (_client.IsConnected) return;
                    await _client.ConnectAsync(_options, CancellationToken.None);
                    _logger.LogInformation("[MQTT] Reconectado exitosamente en intento {Attempt}", i);
                    return;
                }
                finally
                {
                    _connectLock.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[MQTT] Intento {Attempt}/{Max} fallido", i, maxRetries);
                if (i < maxRetries)
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, i))); // backoff exponencial
            }
        }

        _logger.LogError("[MQTT] No se pudo reconectar después de {Max} intentos", maxRetries);
    }

    private async Task PublishAsync(MqttApplicationMessage message)
    {
        if (_client == null || !_client.IsConnected)
        {
            _logger.LogWarning("[MQTT] No conectado, intentando reconectar antes de publicar...");
            await TryReconnectAsync();
        }

        if (_client == null || !_client.IsConnected)
        {
            _logger.LogError("[MQTT] No se pudo publicar: cliente no disponible");
            return;
        }

        await _client.PublishAsync(message, CancellationToken.None);
    }

    public async Task PublishPowerUpAsync(string roomId, PowerUpEvent powerUp)
    {
        var topic = $"game/{roomId}/powerup";
        var payload = JsonSerializer.Serialize(powerUp, JsonOptions);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false)
            .Build();

        await PublishAsync(message);
        _logger.LogInformation("[MQTT] PowerUp publicado en {Topic}: {Type}", topic, powerUp.Type);

        await _redis.StorePowerUpEventAsync(roomId, powerUp);
    }

    public async Task PublishCollisionAsync(string roomId, CollisionEvent collision)
    {
        var topic = $"game/{roomId}/collision";
        var payload = JsonSerializer.Serialize(collision, JsonOptions);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.ExactlyOnce)
            .WithRetainFlag(false)
            .Build();

        await PublishAsync(message);
        _logger.LogInformation("[MQTT] Colisión publicada en {Topic}", topic);

        await _redis.StoreCollisionEventAsync(roomId, collision);
    }

    public async Task PublishGameEndAsync(string roomId, GameEndEvent gameEnd)
    {
        var topic = $"game/{roomId}/gameend";
        var payload = JsonSerializer.Serialize(gameEnd, JsonOptions);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false)
            .Build();

        await PublishAsync(message);
        _logger.LogInformation("[MQTT] Fin de juego publicado en {Topic}", topic);
    }

    public async Task DisconnectAsync()
    {
        if (_client != null && _client.IsConnected)
        {
            await _client.DisconnectAsync();
            _logger.LogInformation("[MQTT] Desconectado manualmente");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _client?.Dispose();
        _connectLock.Dispose();
    }
}

public record PowerUpEvent(
    string Type,
    double X,
    double Y,
    string Id,
    long Timestamp
);

public record CollisionEvent(
    string Player1Id,
    string Player2Id,
    double X,
    double Y,
    int Damage,
    long Timestamp
);

public record GameEndEvent(
    string WinnerId,
    string WinnerName,
    int FinalScore,
    List<PlayerResult> Results,
    long Timestamp
);

public record PlayerResult(
    string PlayerId,
    string PlayerName,
    int Score,
    int Kills,
    int Deaths
);