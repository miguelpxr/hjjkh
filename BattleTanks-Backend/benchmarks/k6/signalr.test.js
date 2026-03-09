import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend, Rate } from 'k6/metrics';


const negotiateTime = new Trend('signalr_negotiate_ms');
const errorRate     = new Rate('signalr_error_rate');

// 20 jugadores enviando movimiento en tiempo real
export const options = {
  stages: [
    { duration: '10s', target: 10 },
    { duration: '30s', target: 20 },
    { duration: '10s', target: 0  },
  ],
  thresholds: {
    signalr_negotiate_ms: ['p(95)<2000'],
    signalr_error_rate:   ['rate<0.10'],
  },
};

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5111';

// setup: crear usuaro y obtener tokenn
export function setup() {
  const headers = { 'Content-Type': 'application/json' };
  const res = http.post(
    `${BASE_URL}/api/auth/register`,
    JSON.stringify({
      name: 'SignalRTestUser',
      email: `signalr_setup_${Date.now()}@test.com`,
      password: 'Test1234!',
    }),
    { headers }
  );
  const token = JSON.parse(res.body)?.token;
  return { token };
}

export default function (data) {
  const token = data?.token || '';
  const headers = {
    'Content-Type':  'application/json',
    'Authorization': `Bearer ${token}`,
  };

  const negRes = http.post(
    `${BASE_URL}/hubs/game/negotiate?negotiateVersion=1`,
    null,
    { headers, tags: { endpoint: 'signalr_negotiate' } }
  );

  negotiateTime.add(negRes.timings.duration);
  errorRate.add(negRes.status >= 400);

  check(negRes, {
    'SignalR negotiate → 200':          (r) => r.status === 200,
    'SignalR negotiate → tiene connectionId': (r) => {
      try { return JSON.parse(r.body)?.connectionId !== undefined; }
      catch { return false; }
    },
    'SignalR negotiate → tiempo < 2s':  (r) => r.timings.duration < 2000,
  });

  sleep(1);
}