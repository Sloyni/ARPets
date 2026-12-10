import { execFileSync } from 'node:child_process';
import { X509Certificate, randomUUID } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

export function localTls(directory, address) {
  mkdirSync(directory, { recursive: true });
  const openssl = process.env.ARPETS_OPENSSL || 'C:/Program Files/Git/usr/bin/openssl.exe';
  const file = name => join(directory, name);
  const run = (...args) => execFileSync(openssl, args, { windowsHide: true, stdio: 'pipe' });
  const rootConfig = file('root.cnf');
  const rootKey = file('root.key');
  const rootCert = file('root.pem');
  const leafConfig = file('server.cnf');
  const leafKey = file('server.key');
  const leafCert = file('server.pem');
  const valid = path => existsSync(path) && new Date(new X509Certificate(readFileSync(path)).validTo).getTime() > Date.now() + 86400000;

  const newRoot = !existsSync(rootKey) || !valid(rootCert);
  if (newRoot) {
    writeFileSync(rootConfig, '[req]\ndistinguished_name=dn\nprompt=no\nx509_extensions=ca\n[dn]\nCN=ARPets - certificat local\n[ca]\nbasicConstraints=critical,CA:TRUE,pathlen:0\nkeyUsage=critical,keyCertSign,cRLSign\nsubjectKeyIdentifier=hash\n');
    run('req', '-new', '-x509', '-newkey', 'rsa:2048', '-nodes', '-sha256', '-days', '365',
      '-config', rootConfig, '-keyout', rootKey, '-out', rootCert);
  }
  if (newRoot || !existsSync(leafKey) || !valid(leafCert) ||
      !new X509Certificate(readFileSync(leafCert)).checkIP(address)) {
    const request = file('server.csr');
    writeFileSync(leafConfig, '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=' + address +
      '\n[server]\nbasicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=IP:' + address + ',IP:127.0.0.1\n');
    run('req', '-new', '-newkey', 'rsa:2048', '-nodes', '-sha256',
      '-config', leafConfig, '-keyout', leafKey, '-out', request);
    run('x509', '-req', '-in', request, '-CA', rootCert, '-CAkey', rootKey, '-CAcreateserial',
      '-days', '30', '-sha256', '-extfile', leafConfig, '-extensions', 'server', '-out', leafCert);
  }
  const root = new X509Certificate(readFileSync(rootCert));
  const certId = root.fingerprint256.replaceAll(':', '').slice(0, 12).toLowerCase();
  const profile = `<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>PayloadType</key><string>Configuration</string>
<key>PayloadVersion</key><integer>1</integer>
<key>PayloadIdentifier</key><string>local.arpets.${certId}</string>
<key>PayloadUUID</key><string>${randomUUID()}</string>
<key>PayloadDisplayName</key><string>ARPets - certificat local</string>
<key>PayloadContent</key><array><dict>
<key>PayloadType</key><string>com.apple.security.root</string>
<key>PayloadVersion</key><integer>1</integer>
<key>PayloadIdentifier</key><string>local.arpets.${certId}.root</string>
<key>PayloadUUID</key><string>${randomUUID()}</string>
<key>PayloadDisplayName</key><string>ARPets - certificat local</string>
<key>PayloadCertificateFileName</key><string>ARPets-LAN.cer</string>
<key>PayloadContent</key><data>${root.raw.toString('base64')}</data>
</dict></array></dict></plist>`;
  return { key: readFileSync(leafKey), cert: Buffer.concat([readFileSync(leafCert), readFileSync(rootCert)]), profile };
}
