#!/usr/bin/env node
/* Local stub server for DingTalk / WeCom contacts API used by full-regression. */
const http = require('http');

const portIndex = process.argv.indexOf('--port');
const port = portIndex >= 0 && process.argv[portIndex + 1] ? Number(process.argv[portIndex + 1]) : 19091;

function sendJson(res, status, body) {
  const text = JSON.stringify(body);
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' });
  res.end(text);
}
function readBody(req) {
  return new Promise((resolve) => {
    let data = '';
    req.on('data', (chunk) => (data += chunk));
    req.on('end', () => resolve(data));
  });
}

const server = http.createServer(async (req, res) => {
  const url = new URL(req.url, `http://127.0.0.1:${port}`);
  const path = url.pathname;
  if (path === '/health') {
    sendJson(res, 200, { status: 'ok' });
    return;
  }
  if (path === '/dingtalk/gettoken') {
    sendJson(res, 200, { errcode: 0, access_token: 'mock-dd-token', expires_in: 7200 });
    return;
  }
  if (path === '/dingtalk/topapi/v2/department/listsub') {
    const body = JSON.parse((await readBody(req)) || '{}');
    const deptId = Number(body.dept_id || 1);
    sendJson(res, 200, {
      errcode: 0,
      result: deptId === 1 ? [{ dept_id: 101, name: '研发部', parent_id: 1 }] : [],
    });
    return;
  }
  if (path === '/dingtalk/topapi/v2/user/list') {
    const body = JSON.parse((await readBody(req)) || '{}');
    const deptId = Number(body.dept_id || 1);
    sendJson(res, 200, {
      errcode: 0,
      result: {
        has_more: false,
        list:
          deptId === 101
            ? [{ userid: 'dd_u001', name: '钉钉张三', mobile: '13800000001', email: 'dd@example.com', dept_id_list: [101] }]
            : [],
      },
    });
    return;
  }
  if (path === '/wecom/cgi-bin/gettoken') {
    sendJson(res, 200, { errcode: 0, access_token: 'mock-wc-token', expires_in: 7200 });
    return;
  }
  if (path === '/wecom/cgi-bin/department/list') {
    sendJson(res, 200, { errcode: 0, department: [{ id: 201, name: '市场部', parentid: 1 }] });
    return;
  }
  if (path === '/wecom/cgi-bin/user/list') {
    sendJson(res, 200, {
      errcode: 0,
      userlist: [{ userid: 'wc_u001', name: '企微李四', mobile: '13800000002', email: 'wc@example.com', department: [201] }],
    });
    return;
  }
  sendJson(res, 404, { error: 'not found', path });
});

server.listen(port, '127.0.0.1', () => {
  console.log(`mock contacts server listening on ${port}`);
});
