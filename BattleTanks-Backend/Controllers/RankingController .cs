using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BattleTanks_Backend.Data;
using BattleTanks_Backend.Models;
using System.Diagnostics;

namespace BattleTanks_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RankingController : ControllerBase
{
    private readonly BattleTanksDbContext _db;
    private readonly ILogger<RankingController> _logger;

    public RankingController(BattleTanksDbContext db, ILogger<RankingController> logger)
    {
        _db = db;
        _logger = logger;
    }

   
    [HttpGet]
    public async Task<ActionResult<PagedResult<PlayerRankDto>>> GetRanking(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1) page = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 10;

        var sw = Stopwatch.StartNew();

        var query = _db.Players
            .AsNoTracking()
            .OrderByDescending(p => p.TotalScore)
            .Select(p => new PlayerRankDto(
                p.Id,
                p.Name,
                p.TotalScore,
                p.Wins,
                p.GamesPlayed
            ));

        var total = await query.CountAsync();
        var players = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        sw.Stop();
        _logger.LogInformation("[Benchmark] GetRanking (AsNoTracking+Paging): {ElapsedMs} ms | page={Page} size={Size}",
            sw.ElapsedMilliseconds, page, pageSize);

        return Ok(new PagedResult<PlayerRankDto>(players, total, page, pageSize));
    }

   
    [HttpGet("top10")]
    public async Task<ActionResult<List<PlayerRankDto>>> GetTop10()
    {
        var sw = Stopwatch.StartNew();

        var top = await _db.Players
            .AsNoTracking()
            .OrderByDescending(p => p.TotalScore)
            .Take(10)
            .Select(p => new PlayerRankDto(p.Id, p.Name, p.TotalScore, p.Wins, p.GamesPlayed))
            .ToListAsync();

        sw.Stop();
        _logger.LogInformation("[Benchmark] GetTop10 (AsNoTracking): {ElapsedMs} ms", sw.ElapsedMilliseconds);

        return Ok(top);
    }

   
    [HttpPost("bulk-scores")]
    public async Task<ActionResult> BulkInsertScores([FromBody] List<BulkScoreRequest> requests)
    {
        if (requests == null || requests.Count == 0)
            return BadRequest("No se proporcionaron scores");

        var sw = Stopwatch.StartNew();

        var scores = requests.Select(r => new Score
        {
            Id = Guid.NewGuid(),
            PlayerId = r.PlayerId,
            Points = r.Points,
            Date = DateTime.UtcNow
        }).ToList();

        _db.Scores.AddRange(scores);

        await _db.SaveChangesAsync();

        var playerIds = requests.Select(r => r.PlayerId).Distinct().ToList();
        var players = await _db.Players
            .Where(p => playerIds.Contains(p.Id))
            .ToListAsync();

        foreach (var player in players)
        {
            var added = requests
                .Where(r => r.PlayerId == player.Id)
                .Sum(r => r.Points);
            player.TotalScore += added;
            player.GamesPlayed++;
        }

        await _db.SaveChangesAsync();

        sw.Stop();
        _logger.LogInformation("[Benchmark] BulkInsert {Count} scores: {ElapsedMs} ms",
            scores.Count, sw.ElapsedMilliseconds);

        return Ok(new { inserted = scores.Count, elapsedMs = sw.ElapsedMilliseconds });
    }

    [HttpGet("benchmark")]
    public async Task<ActionResult<BenchmarkResult>> RunBenchmark()
    {
        var swTracking = Stopwatch.StartNew();
        var withTracking = await _db.Players
            .OrderByDescending(p => p.TotalScore)
            .Take(50)
            .ToListAsync();
        swTracking.Stop();

        var swNoTracking = Stopwatch.StartNew();
        var withoutTracking = await _db.Players
            .AsNoTracking()
            .OrderByDescending(p => p.TotalScore)
            .Take(50)
            .ToListAsync();
        swNoTracking.Stop();

        _logger.LogInformation("[Benchmark] Tracking: {T}ms | AsNoTracking: {NT}ms",
            swTracking.ElapsedMilliseconds, swNoTracking.ElapsedMilliseconds);

        return Ok(new BenchmarkResult(
            TrackingMs: swTracking.ElapsedMilliseconds,
            NoTrackingMs: swNoTracking.ElapsedMilliseconds,
            RecordCount: 50,
            ImprovementPercent: swTracking.ElapsedMilliseconds > 0
                ? Math.Round((1.0 - (double)swNoTracking.ElapsedMilliseconds / swTracking.ElapsedMilliseconds) * 100, 2)
                : 0
        ));
    }
}

public record PlayerRankDto(Guid Id, string Name, int TotalScore, int Wins, int GamesPlayed);
public record BulkScoreRequest(Guid PlayerId, int Points);
public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);
public record BenchmarkResult(long TrackingMs, long NoTrackingMs, int RecordCount, double ImprovementPercent);