import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend, Rate } from 'k6/metrics';

const responseTime = new Trend('response_time_ms');
const errorRate    = new Rate('error_rate');


export const options = {
  stages: [
    { duration: '15s', target: 5  }, 
    { duration: '30s', target: 5  },
    { duration: '10s', target: 0  },
  ],
  thresholds: {
    http_req_duration: ['p(95)<500'],
    error_rate:        ['rate<0.05'],
  },
};

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5111';

export default function () {
  const roomsRes = http.get(`${BASE_URL}/api/room`, {
    tags: { endpoint: 'get_rooms' },
  });

  responseTime.add(roomsRes.timings.duration);
  errorRate.add(roomsRes.status >= 400);

  check(roomsRes, {
    'GET /api/room → status 200':       (r) => r.status === 200,
    'GET /api/room → tiempo < 300 ms':  (r) => r.timings.duration < 300,
    'GET /api/room → body no vacío':    (r) => r.body && r.body.length > 0,
  });

  sleep(1);

  const weatherRes = http.get(`${BASE_URL}/weatherforecast`, {
    tags: { endpoint: 'get_weather' },
  });

  responseTime.add(weatherRes.timings.duration);
  errorRate.add(weatherRes.status >= 400);

  check(weatherRes, {
    'GET /weatherforecast → status 200':      (r) => r.status === 200,
    'GET /weatherforecast → tiempo < 300 ms': (r) => r.timings.duration < 300,
  });

  sleep(1);
}