// PDF infra 3, page 27 : montée puis descente de la charge sur une route de calcul local (sans Riot).
// Lancé par scripts\k6.ps1, qui fournit URL (https://app.IP.sslip.io/api/public/load).
import http from 'k6/http';
import { check } from 'k6';

export const options = {
  stages: [
    { duration: '1m', target: 5 },
    { duration: '3m', target: 20 },
    { duration: '30s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.05'],
  },
};

export default function () {
  const response = http.get(__ENV.URL);
  check(response, { 'statut 200': (r) => r.status === 200 });
}
