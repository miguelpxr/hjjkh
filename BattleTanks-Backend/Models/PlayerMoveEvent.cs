namespace BattleTanks_Backend.Models;

public record PlayerMoveEvent(
    string playerId,
    string playerName,
    string direction,
    long timestamp,
    double x,
    double y
);

public record BulletFiredEvent(
    string shooterId,
    string bulletId,
    double x,
    double y,
    double vx,
    double vy
);

public record BulletHitEvent(
    string targetPlayerId,
    string bulletId,
    int damage
);

public record TileDestroyedEvent(
    int row,
    int col
);