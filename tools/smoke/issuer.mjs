import { generateKeyPairSync, sign } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { createServer } from 'node:https';

const issuer = 'https://issuer:8443/';
const client = 'elwark.billing.worker';
const scope = 'billing.maintenance';
const keyId = 'smoke';
const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'secp384r1' });
const jwk = { ...publicKey.export({ format: 'jwk' }), kid: keyId, alg: 'ES384', use: 'sig' };

function encode(value) {
    return Buffer.from(JSON.stringify(value)).toString('base64url');
}

function issueToken() {
    const now = Math.floor(Date.now() / 1000);
    const header = encode({ alg: 'ES384', typ: 'at+jwt', kid: keyId });
    const claims = encode({
        iss: issuer, aud: 'billing-maintenance', sub: client, client_id: client,
        gty: 'client_credentials', scope, iat: now, nbf: now, exp: now + 60
    });
    const input = header + '.' + claims;
    const signature = sign('sha384', Buffer.from(input), { key: privateKey, dsaEncoding: 'ieee-p1363' });

    return input + '.' + signature.toString('base64url');
}

const tls = {
    key: readFileSync('/tls/issuer.key'),
    cert: readFileSync('/tls/issuer.crt'),
    minVersion: 'TLSv1.3'
};

createServer(tls, async (request, response) => {
    response.setHeader('content-type', 'application/json');
    if (request.method === 'GET' && request.url === '/.well-known/openid-configuration') {
        response.end(JSON.stringify({ issuer, jwks_uri: issuer + 'keys', token_endpoint: issuer + 'connect/token' }));
    } else if (request.method === 'GET' && request.url === '/keys') {
        response.end(JSON.stringify({ keys: [jwk] }));
    } else if (request.method === 'POST' && request.url === '/connect/token') {
        const chunks = [];
        for await (const chunk of request) chunks.push(chunk);
        const form = new URLSearchParams(Buffer.concat(chunks).toString());
        if (form.get('client_id') === client && form.get('scope') === scope
            && form.get('grant_type') === 'client_credentials'
            && form.get('client_secret') === process.env.BILLING_WORKER_CLIENT_SECRET) {
            response.end(JSON.stringify({ access_token: issueToken(), token_type: 'Bearer', expires_in: 60 }));
        } else {
            response.writeHead(401).end();
        }
    } else {
        response.writeHead(404).end();
    }
}).listen(8443);
