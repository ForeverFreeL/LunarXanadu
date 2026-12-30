#!/usr/bin/env node
/* Minimal LDAPv3 server for local integration tests (Bind + Search user). */
const net = require('net');

const portIndex = process.argv.indexOf('--port');
const port = portIndex >= 0 && process.argv[portIndex + 1] ? Number(process.argv[portIndex + 1]) : 1389;

function encodeLength(length) {
  if (length < 128) return Buffer.from([length]);
  const bytes = [];
  let n = length;
  while (n > 0) {
    bytes.unshift(n & 0xff);
    n = Math.floor(n / 256);
  }
  return Buffer.from([0x80 | bytes.length, ...bytes]);
}
function tlv(tag, content) {
  return Buffer.concat([Buffer.from([tag]), encodeLength(content.length), content]);
}
function encodeIntTagged(tag, value) {
  if (value === 0) return tlv(tag, Buffer.from([0]));
  const bytes = [];
  let n = value;
  while (n > 0) {
    bytes.unshift(n & 0xff);
    n = Math.floor(n / 256);
  }
  if (bytes[0] & 0x80) bytes.unshift(0);
  return tlv(tag, Buffer.from(bytes));
}
function readTlv(buf, offset) {
  const tag = buf[offset];
  let length = buf[offset + 1];
  let header = 2;
  if (length & 0x80) {
    const count = length & 0x7f;
    length = 0;
    for (let i = 0; i < count; i++) length = length * 256 + buf[offset + 2 + i];
    header = 2 + count;
  }
  const content = buf.subarray(offset + header, offset + header + length);
  return { tag, content, next: offset + header + length };
}
function parseMessageId(content) {
  const tlvId = readTlv(content, 0);
  let value = 0;
  for (const b of tlvId.content) value = value * 256 + b;
  return { messageId: value, offset: tlvId.next };
}
function ldapMessage(messageId, op) {
  return tlv(0x30, Buffer.concat([encodeIntTagged(0x02, messageId), op]));
}
function ldapResult(tag, code) {
  return tlv(tag, Buffer.concat([encodeIntTagged(0x0a, code), tlv(0x04, Buffer.alloc(0)), tlv(0x04, Buffer.alloc(0))]));
}
function searchEntry(dn, attrs) {
  const attributes = attrs.map(([name, values]) =>
    tlv(0x30, Buffer.concat([tlv(0x04, Buffer.from(name)), tlv(0x31, Buffer.concat(values.map((v) => tlv(0x04, Buffer.from(String(v))))))])),
  );
  return tlv(0x64, Buffer.concat([tlv(0x04, Buffer.from(dn)), tlv(0x30, Buffer.concat(attributes))]));
}

function processMessage(data, socket) {
  const outer = readTlv(data, 0);
  const { messageId, offset } = parseMessageId(outer.content);
  const op = readTlv(outer.content, offset);
  if (op.tag === 0x60) {
    // BindRequest
    let pos = 0;
    const version = readTlv(op.content, pos);
    pos = version.next;
    const nameTlv = readTlv(op.content, pos);
    pos = nameTlv.next;
    const authTlv = readTlv(op.content, pos);
    const dn = nameTlv.content.toString('utf8');
    const password = authTlv.content.toString('utf8');
    const validUser = dn.includes('uid=ldapuser') && password === 'Ldap@123456';
    const validAdmin = dn.includes('cn=admin') && password === 'adminpass';
    socket.write(ldapMessage(messageId, ldapResult(0x61, validUser || validAdmin ? 0 : 49)));
    return;
  }
  if (op.tag === 0x63) {
    // SearchRequest
    socket.write(
      ldapMessage(
        messageId,
        searchEntry('uid=ldapuser,ou=people,dc=example,dc=com', [
          ['displayName', ['LDAP 测试用户']],
          ['cn', ['ldapuser']],
          ['uid', ['ldapuser']],
          ['mail', ['ldap-smoke@example.com']],
          ['mobile', ['13900000000']],
        ]),
      ),
    );
    socket.write(ldapMessage(messageId, ldapResult(0x65, 0)));
    return;
  }
  if (op.tag === 0x42) {
    socket.end();
  }
}

const server = net.createServer((socket) => {
  let buffer = Buffer.alloc(0);
  socket.on('data', (chunk) => {
    buffer = Buffer.concat([buffer, chunk]);
    while (buffer.length >= 2) {
      let length = buffer[1];
      let header = 2;
      if (length & 0x80) {
        const count = length & 0x7f;
        if (buffer.length < 2 + count) return;
        length = 0;
        for (let i = 0; i < count; i++) length = length * 256 + buffer[2 + i];
        header = 2 + count;
      }
      const total = header + length;
      if (buffer.length < total) return;
      const message = buffer.subarray(0, total);
      buffer = buffer.subarray(total);
      try {
        processMessage(message, socket);
      } catch (error) {
        console.error('ldap mock error', error.message);
      }
    }
  });
});

server.listen(port, '127.0.0.1', () => {
  console.log(`mock ldap server listening on ${port}`);
});
