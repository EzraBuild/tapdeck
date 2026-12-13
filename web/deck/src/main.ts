import { PROTOCOL_VERSION } from '@tapdeck/shared';

const app = document.getElementById('app');
if (app) app.dataset.protocol = String(PROTOCOL_VERSION);
