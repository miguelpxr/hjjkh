package battletanks

import io.gatling.core.Predef._
import io.gatling.http.Predef._
import scala.concurrent.duration._

class RankingBenchmark extends Simulation {

  val httpProtocol = http
    .baseUrl("http://localhost:5111")
    .acceptHeader("application/json")
    .contentTypeHeader("application/json")
    .userAgentHeader("Gatling/BattleTanks-Lab09")

  val loginBody = """{"email":"aleja@test.com","password":"123456"}"""

  val loginScenario = scenario("Login Flow")
    .exec(
      http("POST /api/auth/login")
        .post("/api/auth/login")
        .body(StringBody(loginBody))
        .check(status.is(200))
        .check(jsonPath("$.token").saveAs("authToken"))
    )
    .pause(1.second)

  val rankingScenario = scenario("Login + Ranking Flow")
    .exec(
      http("POST /api/auth/login")
        .post("/api/auth/login")
        .body(StringBody(loginBody))
        .check(status.is(200))
        .check(jsonPath("$.token").saveAs("authToken"))
    )
    .pause(500.milliseconds)
    .exec(
      http("GET /api/ranking")
        .get("/api/ranking")
        .header("Authorization", "Bearer #{authToken}")
        .check(status.is(200))
    )
    .pause(500.milliseconds)

  val rankingStressScenario = scenario("Ranking Stress")
    .exec(
      http("GET /api/ranking - stress")
        .get("/api/ranking")
        .header("Authorization", "Bearer TOKEN_AQUI")
        .check(status.in(200, 401))
    )

  setUp(
    loginScenario.inject(
      rampUsers(20).during(10.seconds),
      constantUsersPerSec(5).during(20.seconds)
    ),

    rankingScenario.inject(
      nothingFor(5.seconds),
      atOnceUsers(5),
      rampUsers(15).during(15.seconds)
    )
  )
  .protocols(httpProtocol)
  .assertions(
    global.responseTime.percentile(95).lt(500),
    global.successfulRequests.percent.gte(95)
  )
}
