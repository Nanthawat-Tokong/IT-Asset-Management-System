#!/usr/bin/env node
// Prepares a collection generated from OpenAPI for use with the dev environment:
// every request sends {{accessToken}}, and a script signs in when no valid token is held.
// Usage: node scripts/postman-postprocess.mjs docs/postman/itasset.postman_collection.json
import { readFileSync, writeFileSync } from 'node:fs'

const LOGIN_SCRIPT = `
const isAuthRequest = pm.request.url.getPath().includes('/auth/');
const token = pm.environment.get('accessToken');
const expiresAt = Date.parse(pm.environment.get('accessTokenExpiresAt') || '');
const isUsable = token && expiresAt > Date.now() + 5000;

if (!isAuthRequest && !isUsable) {
  pm.sendRequest({
    url: pm.variables.replaceIn('{{baseUrl}}/api/v1/auth/login'),
    method: 'POST',
    header: { 'Content-Type': 'application/json' },
    body: {
      mode: 'raw',
      raw: JSON.stringify({
        username: pm.environment.get('username'),
        password: pm.environment.get('password'),
      }),
    },
  }, (error, response) => {
    if (error || response.code !== 200) {
      console.error('Sign-in failed', error || response.code);
      return;
    }
    const session = response.json();
    pm.environment.set('accessToken', session.accessToken);
    pm.environment.set('accessTokenExpiresAt', session.expiresAt);
  });
}
`.trim()

/** Requests must inherit the collection's bearer token, so their own auth settings are removed. */
function inheritAuth(items) {
  for (const item of items) {
    if (item.item) inheritAuth(item.item)
    if (item.request) delete item.request.auth
  }
}

const [path] = process.argv.slice(2)
if (!path) {
  console.error('Usage: node scripts/postman-postprocess.mjs <collection.json>')
  process.exit(1)
}

const collection = JSON.parse(readFileSync(path, 'utf8'))

collection.auth = {
  type: 'bearer',
  bearer: [{ key: 'token', value: '{{accessToken}}', type: 'string' }],
}
collection.event = [
  ...(collection.event ?? []).filter((event) => event.listen !== 'prerequest'),
  { listen: 'prerequest', script: { type: 'text/javascript', exec: LOGIN_SCRIPT.split('\n') } },
]
// The environment supplies baseUrl; a collection default would hide a missing environment.
collection.variable = (collection.variable ?? []).filter((variable) => variable.key !== 'baseUrl')
inheritAuth(collection.item ?? [])

writeFileSync(path, `${JSON.stringify(collection, null, 2)}\n`)
console.log(`Updated ${path}`)
