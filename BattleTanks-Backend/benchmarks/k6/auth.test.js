import http from 'k6/http';
import { check, sleep } from 'k6';
import { Trend, Rate, Counter } from 'k6/metrics';

const registerTime = new Trend('register_response_ms');
const loginTime    = new Trend('login_response_ms');
const errorRate    = new Rate('auth_error_rate');
const errors4xx    = new Counter('errors_4xx');
const errors5xx    = new Counter('errors_5xx');

export const options = {
  stages: [
    { duration: '10s', target: 20  },
    { duration: '30s', target: 100 },
    { duration: '10s', target: 0   },
  ],
  thresholds: {
    register_response_ms: ['p(95)<1000'],
    login_response_ms:    ['p(95)<500'],
    auth_error_rate:      ['rate<0.05'],
  },
};

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5111';

export default function () {
  const uid   = `${__VU}_${__ITER}_${Date.now()}`;
  const email = `user_${uid}@battletest.com`;
  const name  = `Player_${uid}`;
  const pass  = 'Test1234!';

  const headers = { 'Content-Type': 'application/json' };

  const regRes = http.post(
    `${BASE_URL}/api/auth/register`,
    JSON.stringify({ name, email, password: pass }),
    { headers, tags: { endpoint: 'register' } }
  );

  registerTime.add(regRes.timings.duration);
  errorRate.add(regRes.status >= 400);
  if (regRes.status >= 400 && regRes.status < 500) errors4xx.add(1);
  if (regRes.status >= 500) errors5xx.add(1);

  check(regRes, {
    'POST /api/auth/register → 200':        (r) => r.status === 200,
    'register → tiene token':               (r) => JSON.parse(r.body)?.token !== undefined,
    'register → tiempo < 1000 ms':          (r) => r.timings.duration < 1000,
  });

  sleep(0.5);

  const loginRes = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({ email, password: pass }),
    { headers, tags: { endpoint: 'login' } }
  );

  loginTime.add(loginRes.timings.duration);
  errorRate.add(loginRes.status >= 400);
  if (loginRes.status >= 400 && loginRes.status < 500) errors4xx.add(1);
  if (loginRes.status >= 500) errors5xx.add(1);

  check(loginRes, {
    'POST /api/auth/login → 200':       (r) => r.status === 200,
    'login → tiene token':              (r) => JSON.parse(r.body)?.token !== undefined,
    'login → tiempo < 500 ms':         (r) => r.timings.duration < 500,
  });

  sleep(1);
}