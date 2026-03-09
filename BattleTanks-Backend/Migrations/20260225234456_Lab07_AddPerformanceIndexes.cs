using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BattleTanks_Backend.Migrations
{
    /// <inheritdoc />
    public partial class Lab07_AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Scores_PlayerId",
                table: "Scores");

            migrationBuilder.CreateIndex(
                name: "IX_Scores_PlayerId_Date",
                table: "Scores",
                columns: new[] { "PlayerId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Scores_Points_Desc",
                table: "Scores",
                column: "Points",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Players_TotalScore_Desc",
                table: "Players",
                column: "TotalScore",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Players_Wins",
                table: "Players",
                column: "Wins");

            migrationBuilder.CreateIndex(
                name: "IX_GameSessions_SelectedMap",
                table: "GameSessions",
                column: "SelectedMap");

            migrationBuilder.CreateIndex(
                name: "IX_GameSessions_State",
                table: "GameSessions",
                column: "State");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Scores_PlayerId_Date",
                table: "Scores");

            migrationBuilder.DropIndex(
                name: "IX_Scores_Points_Desc",
                table: "Scores");

            migrationBuilder.DropIndex(
                name: "IX_Players_TotalScore_Desc",
                table: "Players");

            migrationBuilder.DropIndex(
                name: "IX_Players_Wins",
                table: "Players");

            migrationBuilder.DropIndex(
                name: "IX_GameSessions_SelectedMap",
                table: "GameSessions");

            migrationBuilder.DropIndex(
                name: "IX_GameSessions_State",
                table: "GameSessions");

            migrationBuilder.CreateIndex(
                name: "IX_Scores_PlayerId",
                table: "Scores",
                column: "PlayerId");
        }
    }
}
