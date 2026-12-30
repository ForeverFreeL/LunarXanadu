#!/usr/bin/env node
/*
 * 代码注释增强工具（幂等，可重复执行）：
 * 1. 后端 C# 文件：补充文件头、类型、枚举成员、接口成员、构造函数、方法、属性、公共字段的 XML 注释；
 * 2. 前端 Vue / JS 与移动端页面：补充文件头、脚本区块、响应式状态、方法/接口函数注释；
 * 3. 仅补充缺失注释，不改动任何已有代码逻辑与已有注释。
 */
const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..');
const hits = { cs: 0, vue: 0, js: 0 };

/* 业务词汇中英对照表：用于根据标识符自动生成中文说明 */
const WORDS = {
  get: '获取', set: '设置', create: '创建', add: '新增', insert: '写入', update: '更新', edit: '编辑',
  delete: '删除', remove: '移除', clear: '清空', reset: '重置', save: '保存', load: '加载', unload: '卸载',
  reload: '重载', list: '列表', query: '查询', search: '搜索', find: '查找', page: '分页', paged: '分页',
  pageindex: '页码', pagesize: '每页数量', total: '总数', count: '数量', all: '全部', batch: '批量',
  single: '单个', detail: '详情', history: '历史', info: '信息', status: '状态', version: '版本',
  toggle: '切换', enable: '启用', enabled: '已启用', disable: '禁用', disabled: '已禁用', active: '激活',
  start: '启动', stop: '停止', run: '运行', running: '运行中', execute: '执行', invoke: '调用',
  install: '安装', uninstall: '卸载', publish: '发布', subscribe: '订阅', sync: '同步', export: '导出',
  import: '导入', download: '下载', upload: '上传', preview: '预览', render: '渲染', generate: '生成',
  parse: '解析', resolve: '解析', build: '构建', format: '格式化', normalize: '规范化', mask: '脱敏',
  validate: '校验', verify: '验证', check: '检查', test: '测试', send: '发送', fetch: '拉取', pull: '拉取',
  push: '推送', receive: '接收', handle: '处理', encrypt: '加密', decrypt: '解密', sign: '签名',
  escape: '转义', map: '映射', convert: '转换', compare: '比较', refresh: '刷新', revoke: '撤销',
  grant: '授权', confirm: '确认', complete: '完成', cancel: '取消', close: '关闭', open: '打开',
  bind: '绑定', unbind: '解绑', retry: '重试', wait: '等待', apply: '应用', register: '注册',
  configure: '配置', init: '初始化', initialize: '初始化', ensure: '确保', try: '尝试', login: '登录',
  logout: '退出登录', callback: '回调', notify: '通知', read: '读取', write: '写入', copy: '复制',
  user: '用户', users: '用户', role: '角色', roles: '角色', menu: '菜单', permission: '权限',
  permissions: '权限', dept: '部门', department: '部门', departments: '部门', org: '机构',
  organization: '机构', tenant: '租户', tenants: '租户', package: '套餐', packages: '套餐',
  plugin: '插件', plugins: '插件', market: '市场', dict: '字典', data: '数据', type: '类型',
  types: '类型', item: '项', items: '列表项', notice: '公告', message: '消息', messages: '消息',
  notification: '通知', form: '表单', forms: '表单', field: '字段', fields: '字段', schema: '结构',
  flow: '流程', instance: '实例', approval: '审批', task: '任务', tasks: '任务', job: '任务',
  log: '日志', logs: '日志', operation: '操作', token: '令牌', captcha: '验证码', password: '密码',
  profile: '个人资料', account: '账号', auth: '认证', authentication: '认证', authorization: '授权',
  contact: '通讯录', contacts: '通讯录', qr: '二维码', qrcode: '二维码', code: '编码', codes: '编码',
  key: '密钥', keys: '密钥', secret: '凭证', sms: '短信', email: '邮件', template: '模板',
  templates: '模板', print: '打印', file: '文件', files: '文件', storage: '存储', cache: '缓存',
  dashboard: '仪表盘', screen: '大屏', stats: '统计', statistic: '统计', overview: '概览',
  summary: '汇总', record: '记录', records: '记录', name: '名称', title: '标题', content: '内容',
  description: '描述', remark: '备注', value: '值', values: '值', time: '时间', date: '日期',
  request: '请求', response: '响应', result: '结果', dto: 'DTO', entity: '实体', service: '服务',
  controller: '控制器', provider: '提供方', adapter: '适配器', handler: '处理器', middleware: '中间件',
  filter: '过滤器', extension: '扩展', extensions: '扩展', ecosystem: '生态', integration: '集成',
  integrations: '集成', channel: '渠道', channels: '渠道', order: '订单', orders: '订单', pay: '支付',
  payment: '支付', payments: '支付', refund: '退款', trade: '交易', amount: '金额', callbackurl: '回调地址',
  product: '商品', subject: '标题', app: '应用', application: '应用', model: '模型', models: '模型',
  mapper: '映射器', helper: '辅助', util: '工具', utils: '工具', utility: '工具', tool: '工具',
  tools: '工具', crypto: '加密', event: '事件', events: '事件', background: '后台', hub: '中心',
  vendor: '厂商', mock: '模拟', real: '真实', path: '路径', root: '根', url: '链接', uri: '链接',
  host: '主机', port: '端口', address: '地址', flag: '标志', state: '状态', step: '步骤', node: '节点',
  tree: '树', children: '子节点', parent: '父级', level: '层级', scope: '范围', system: '系统',
  admin: '管理员', demo: '示例', sample: '示例', echo: '回显', action: '动作', payload: '负载',
  assembly: '程序集', entry: '入口', option: '选项', options: '选项', setting: '配置', settings: '配置',
  config: '配置', configurations: '配置', permissioncode: '权限码', permissioncodes: '权限码',
  current: '当前', exception: '异常', security: '安全', migration: '迁移', runner: '运行器',
  initializer: '初始化器', context: '上下文', base: '基础', normalized: '规范化', fixed: '固定',
  window: '窗口', random: '随机', hash: '哈希', verifycode: '验证码', checkcode: '验证码',
  health: '健康', probe: '探针', alive: '存活', ready: '就绪', live: '实时', online: '在线',
  offline: '离线', pending: '待处理', completed: '已完成', cancelled: '已取消', failed: '失败',
  success: '成功', error: '错误', errors: '错误', warning: '警告', debug: '调试', trace: '链路',
  tenantid: '租户编号', userid: '用户编号', id: '编号', ids: '编号列表', by: '按', of: '的',
  to: '转', from: '从', with: '带', for: '用于', in: '内', out: '输出', at: '于', on: '事件',
  wechat: '微信', alipay: '支付宝', aliyun: '阿里云', tencent: '腾讯', oauth: 'OAuth',
  ldap: 'LDAP', dingtalk: '钉钉', wecom: '企业微信', db: '数据库', view: '视图', views: '视图',
  dbview: '数据库视图', sql: 'SQL', apijson: 'APIJSON', api: '接口', pdf: 'PDF', sm: 'SM',
  guomi: '国密', k3cloud: 'K3Cloud', rezero: 'ReZero', mqtt: 'MQTT', signalr: 'SignalR',
  pii: 'PII', jwt: 'JWT', signal: '信号', domain: '领域', seed: '种子', runtime: '运行时',
  packageinstall: '插件包安装', pluginpackage: '插件包', pluginpackages: '插件包',
  change: '修改', providers: '提供方', addresses: '地址', statuses: '状态', schemas: '结构',
  sections: '分区', sessions: '会话', tickets: '票据', aliases: '别名', nickname: '昵称',
  mobile: '手机号', phone: '电话', mail: '邮箱', excel: 'Excel', word: 'Word', image: '图片',
  images: '图片', database: '数据库', tables: '表', table: '表', columns: '列', column: '列',
  proxy: '代理', client: '客户端', server: '服务端', redis: 'Redis', queue: '队列', meta: '元数据',
  street: '街道', gender: '性别', birthday: '生日', avatar: '头像', sort: '排序', ordernum: '排序号',
  parentid: '父级编号', createby: '创建人', updateby: '更新人', createtime: '创建时间',
  updatetime: '更新时间', isdeleted: '是否删除', expire: '过期', expiretime: '过期时间',
  anon: '匿名', args: '参数', params: '参数', props: '属性', refs: '引用', data: '数据',
  menus: '菜单', authorize: '授权', auto: '自动', dn: 'DN', use: '使用', ssl: 'SSL', tls: 'TLS',
  loading: '加载状态', rows: '表格数据', pagination: '分页参数', form: '表单数据', modal: '弹窗状态',
  visible: '显示状态', keyword: '关键字', current: '当前页', selectedrowkeys: '选中行键',
  columns: '表格列', active: '激活状态', mode: '模式', countdown: '倒计时', options: '选项列表',
  detail: '详情数据', editform: '编辑表单', rules: '校验规则', passwordexpired: '密码过期状态',
  unitprice: '单价', quantity: '数量', stock: '库存', sku: 'SKU', barcode: '条码', category: '分类',
  brand: '品牌', supplier: '供应商', customer: '客户', warehouse: '仓库', location: '位置',
  equipment: '设备', device: '设备', alarm: '告警', metric: '指标', series: '序列', datasource: '数据源',
  chart: '图表', option: '配置项', color: '颜色', size: '尺寸', width: '宽度', height: '高度',
  left: '左侧', right: '右侧', top: '顶部', bottom: '底部', center: '居中', disabled: '禁用',
  readonly: '只读', placeholder: '占位提示', required: '必填', min: '最小值', max: '最大值',
  step: '步长', label: '标签', field: '字段', valuefield: '值字段', labelfield: '标签字段',
  children: '子节点', parentid: '父级编号', level: '层级', sort: '排序', remark: '备注',
};

/* 常见缩写词：分词前先整体保护，避免被驼峰规则拆散（如 OAuth、APIJSON、PDF） */
const ACRONYMS = [
  'apijson', 'k3cloud', 'signalr', 'dingtalk', 'wechat', 'alipay', 'rezero', 'wecom',
  'qrcode', 'oauth', 'ldap', 'sql', 'pdf', 'sms', 'jwt', 'pii', 'mqtt', 'hmac', 'http',
  'https', 'json', 'csv', 'xml', 'html', 'dto', 'api', 'qr', 'id', 'url', 'uri', 'sm',
  'ui', 'ip', 'sso', 'rbac', 'csrf', 'xss', 'cors', 'tls', 'ssl', 'uuid', 'guid', 'utc', 'db',
].sort((a, b) => b.length - a.length);

const SPECIALS = {
  can: '权限判断',
  getpage: '分页查询',
  topage: '转换为分页结果',
  todto: '转换为 DTO',
  todtolist: '转换为 DTO 列表',
  dto: '数据传输对象',
  request: '请求对象',
  response: '响应对象',
  token: '令牌',
};

const CJK_RE = /[\u4e00-\u9fff]/;

function splitTokens(name) {
  let normalized = String(name).replace(/Async$/, '');
  normalized = normalized.replace(/([a-z0-9])([A-Z])/g, '$1 $2');
  for (const acronym of ACRONYMS) {
    const pattern = new RegExp(`(?<![A-Za-z])${acronym}(?![a-z])`, 'gi');
    normalized = normalized.replace(pattern, ` \u0001${acronym}\u0001 `);
  }
  normalized = normalized
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2');
  return normalized
    .split(/[\s_\-.]+/)
    .map((token) => token.replace(/\u0001/g, ''))
    .filter(Boolean);
}

function joinParts(parts) {
  let result = '';
  for (const part of parts) {
    if (!result) {
      result = part;
      continue;
    }
    const prev = result[result.length - 1];
    const next = part[0];
    const bothCjk = CJK_RE.test(prev) && CJK_RE.test(next);
    result += bothCjk ? part : ' ' + part;
  }
  return result;
}

function translate(name) {
  if (!name) return '';
  const key = String(name).replace(/Async$/, '').toLowerCase();
  if (SPECIALS[key]) return SPECIALS[key];
  const tokens = splitTokens(name);
  let mappedCount = 0;
  const parts = [];
  for (const token of tokens) {
    const lower = token.toLowerCase();
    if (WORDS[lower]) {
      parts.push(WORDS[lower]);
      mappedCount++;
    } else {
      parts.push(token);
    }
  }
  if (!mappedCount) return '';
  return joinParts(parts);
}

function moduleDesc(relative) {
  const p = relative.replace(/\\/g, '/');
  if (p.includes('/LunarXanadu.Core/')) return '核心领域模型、DTO、通用配置与抽象接口';
  if (p.includes('/LunarXanadu.Application/')) return '应用服务、业务逻辑与集成适配';
  if (p.includes('/LunarXanadu.Infrastructure/')) return '基础设施：数据库、缓存、迁移、安全实现';
  if (p.includes('/LunarXanadu.Api/')) return 'Web API 控制器、中间件、过滤器与后台服务';
  if (p.includes('/LunarXanadu.SamplePlugin/')) return '外部插件包示例工程';
  if (p.startsWith('mobile/')) return 'uni-app 移动端页面与公共请求封装';
  if (p.includes('LunarXanadu.Frontend')) return 'Vue 3 管理端页面、组件与接口封装';
  return '项目源码';
}

function readFilePreserveBom(file) {
  const buf = fs.readFileSync(file);
  const hasBom = buf.length >= 3 && buf[0] === 0xef && buf[1] === 0xbb && buf[2] === 0xbf;
  return { text: (hasBom ? buf.subarray(3) : buf).toString('utf8'), hasBom };
}

function writeFilePreserveBom(file, text, hasBom) {
  const data = Buffer.from(text, 'utf8');
  fs.writeFileSync(file, hasBom ? Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), data]) : data);
}

function getRelative(file) {
  return path.relative(root, file).replace(/\\/g, '/');
}

function isCommentLine(trim) {
  return trim.startsWith('///') || trim.startsWith('//') || trim.startsWith('/*') || trim.startsWith('*') || trim.startsWith('*/');
}

function previousNonEmpty(lines, index) {
  for (let i = Math.min(index - 1, lines.length - 1); i >= 0; i--) {
    const trim = lines[i].trim();
    if (trim) return { index: i, trim };
  }
  return { index: -1, trim: '' };
}

function hasCommentAt(lines, additions, index) {
  if (additions.has(index)) return true;
  let i = index - 1;
  while (i >= 0 && !lines[i].trim()) i--;
  if (i >= 0 && isCommentLine(lines[i].trim())) return true;
  return false;
}

function findInsertBeforeAttributes(lines, index) {
  let target = index;
  let i = index - 1;
  while (i >= 0) {
    const trim = lines[i].trim();
    if (!trim) break;
    if (trim.startsWith('[') && trim.endsWith(']')) {
      target = i;
      i--;
      continue;
    }
    break;
  }
  return target;
}

function withIndent(targetLine, docLines) {
  const indent = (String(targetLine).match(/^\s*/) || [''])[0];
  return docLines.map((line) => indent + line);
}

function typeRole(name, kind) {
  if (kind === 'interface') return '接口定义';
  if (kind === 'enum') return '枚举定义';
  if (kind === 'record') return '记录类型';
  if (kind === 'struct') return '结构体';
  if (name.endsWith('Controller')) return 'Web API 控制器';
  if (/(Service|Handler|Adapter|Publisher|Runner|Initializer|Factory|Provider|Validator|Resolver|Middleware)$/.test(name)) return '应用服务/处理器';
  if (name.endsWith('Hub')) return 'SignalR 实时通信中心';
  if (/Event(Args)?$/.test(name)) return '领域/集成事件定义';
  if (/(Settings|Options|Extensions)$/.test(name)) return '配置项/扩展定义';
  if (/(Dto|Request|Response|Result|Query|Model|Vo|Payload)$/.test(name)) return '数据传输对象';
  if (/(Entity|Config|Task|Log|Record|Flow|Instance|User|Role|Menu|Org|Order|History|Ticket|Session)$/.test(name)) return '实体/领域模型';
  if (name.endsWith('Tests')) return '测试类';
  return '类型定义';
}

function locateBraceDelta(line) {
  const cleaned = line
    .replace(/\/\/.*$/, '')
    .replace(/"(?:\\.|[^"\\])*"/g, '""')
    .replace(/'(?:\\.|[^'\\])*'/g, "''");
  let delta = 0;
  for (const ch of cleaned) {
    if (ch === '{') delta++;
    else if (ch === '}') delta--;
  }
  return delta;
}

function enrichCSharp(file) {
  const relative = getRelative(file);
  const original = readFilePreserveBom(file);
  const text = original.text;
  if (!text.trim()) return;
  const lines = text.split(/\r?\n/);
  const changed = [];
  if (!lines.slice(0, 8).some((line) => line.includes('文件说明：'))) {
    changed.push(
      '// ------------------------------------------------------------',
      `// 文件说明：${relative}（${moduleDesc(relative)}）`,
      '// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。',
      '// ------------------------------------------------------------',
    );
  }

  const additions = new Map();
  let currentClass = '';
  let activeTypeKind = null;
  let activeTypeName = '';
  let activeTypeDepth = 0;
  let pendingTypeKind = null;
  let inBlockComment = false;
  let inRawString = false;

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    const trim = line.trim();
    if (inBlockComment) {
      if (trim.includes('*/')) inBlockComment = false;
      continue;
    }
    if (inRawString) {
      if (trim.includes('"""')) inRawString = false;
      continue;
    }
    if (trim.startsWith('/*') && !trim.includes('*/')) {
      inBlockComment = true;
      continue;
    }
    if (trim.includes('"""')) {
      if ((trim.match(/"""/g) || []).length % 2 === 1) inRawString = true;
      continue;
    }
    if (trim.startsWith('//') || trim.startsWith('///')) continue;

    /* 更新接口/枚举内部状态：用于补充无访问修饰符的成员注释 */
    if (activeTypeKind) {
      const delta = locateBraceDelta(line);
      const atTopLevel = activeTypeDepth === 1 && trim && !trim.startsWith('{') && !trim.startsWith('}') && !trim.startsWith('[');
      if (atTopLevel) {
        if (activeTypeKind === 'enum') {
          const enumMatch = line.match(/^(\s+)([A-Za-z_]\w*)\s*(?:=\s*[^,]+)?,?\s*$/);
          if (enumMatch && !/^(get|set|public|private|internal|protected)$/.test(enumMatch[2])) {
            const prev = previousNonEmpty(lines, i);
            if (!isCommentLine(prev.trim)) {
              const target = findInsertBeforeAttributes(lines, i);
              if (!hasCommentAt(lines, additions, target)) {
                additions.set(target, withIndent(lines[target], ['/// <summary>', `/// ${enumMatch[2]} 枚举成员：${translate(enumMatch[2]) || enumMatch[2]}`, '/// </summary>']));
              }
            }
          }
        } else if (activeTypeKind === 'interface') {
          const methodMatch = line.match(/^(\s+)(?:new\s+)?(?:static\s+)?(?:async\s+)?(?:[A-Za-z_][\w<>,\[\]\?\.]*\s+)+([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*\(/);
          const propMatch = line.match(/^(\s+)(?:new\s+)?(?:static\s+)?(?:[A-Za-z_][\w<>,\[\]\?\.]*\s+)+([A-Za-z_]\w*)\s*\{\s*get\s*;/);
          const member = methodMatch || propMatch;
          if (member && !/^(if|for|foreach|while|switch|catch|using|lock|return|new|var)$/.test(member[2])) {
            const prev = previousNonEmpty(lines, i);
            if (!isCommentLine(prev.trim)) {
              const target = findInsertBeforeAttributes(lines, i);
              if (!hasCommentAt(lines, additions, target)) {
                const desc = translate(member[2]) || member[2];
                additions.set(target, withIndent(lines[target], ['/// <summary>', `/// ${desc}（${activeTypeName}.${member[2]}）`, '/// </summary>']));
              }
            }
          }
        }
      }
      activeTypeDepth += delta;
      if (activeTypeDepth <= 0) {
        activeTypeKind = null;
        activeTypeName = '';
        activeTypeDepth = 0;
      }
      continue;
    }

    if (pendingTypeKind && trim.includes('{')) {
      activeTypeKind = pendingTypeKind;
      activeTypeName = currentClass;
      activeTypeDepth = locateBraceDelta(line);
      pendingTypeKind = null;
      if (activeTypeDepth <= 0) {
        activeTypeKind = null;
        activeTypeName = '';
      }
      continue;
    }

    const typeMatch = line.match(/^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly)\s+)*(class|interface|record|struct|enum)\s+([A-Za-z_]\w*)/);
    if (typeMatch) {
      const kind = typeMatch[1];
      const name = typeMatch[2];
      currentClass = name;
      const prev = previousNonEmpty(lines, i);
      if (!isCommentLine(prev.trim)) {
        const target = findInsertBeforeAttributes(lines, i);
        if (!hasCommentAt(lines, additions, target)) {
          additions.set(target, withIndent(lines[target], ['/// <summary>', `/// ${name}：${typeRole(name, kind)}（${relative}）`, '/// </summary>']));
        }
      }
      if (kind === 'enum' || kind === 'interface' || kind === 'record' || kind === 'struct') {
        if (line.includes('{')) {
          activeTypeKind = kind;
          activeTypeName = name;
          activeTypeDepth = locateBraceDelta(line);
          if (activeTypeDepth <= 0) {
            activeTypeKind = null;
            activeTypeName = '';
          }
        } else {
          pendingTypeKind = kind;
        }
        if (kind === 'record' || kind === 'enum' || kind === 'interface') {
          const delta = locateBraceDelta(line);
          if (delta > 0) continue;
        } else {
          continue;
        }
      }
    }

    const methodMatch = line.match(/^(\s+)(?:public|private|protected|internal)\s+(?:(?:static|virtual|override|async|sealed|new|partial|extern|unsafe|readonly)\s+)*(?:(?!class\b|interface\b|record\b|struct\b|enum\b)[A-Za-z_<>,\[\]\?\.0-9\s]+\s+)?([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*\(/);
    if (methodMatch) {
      const name = methodMatch[2];
      const isConstructor = currentClass && name === currentClass;
      const prev = previousNonEmpty(lines, i);
      if (!isCommentLine(prev.trim) && name !== 'if' && name !== 'for' && name !== 'foreach' && name !== 'while' && name !== 'switch' && name !== 'catch' && name !== 'using' && name !== 'lock') {
        const target = findInsertBeforeAttributes(lines, i);
        if (!hasCommentAt(lines, additions, target)) {
          const summary = isConstructor
            ? `构造函数：初始化 ${currentClass} 实例及其依赖`
            : `${translate(name) ? translate(name) + '（' + (currentClass ? currentClass + '.' : '') + name + '）' : '处理 ' + name + ' 相关业务逻辑（' + (currentClass ? currentClass + '.' : '') + name + '）'}`;
          additions.set(target, withIndent(lines[target], ['/// <summary>', `/// ${summary}`, '/// </summary>']));
        }
      }
    } else {
      const propMatch = line.match(/^(\s+)public\s+(?:(?:virtual|override|static|required|new)\s+)*[A-Za-z_][\w<>,\[\]\?\.\s]*\s+([A-Za-z_]\w*)\s*(?:\{\s*get\s*;|=>)/);
      const fieldMatch = line.match(/^(\s+)public\s+(?:static\s+|readonly\s+|const\s+)*[A-Za-z_][\w<>,\[\]\?\.\s]*\s+([A-Za-z_]\w*)\s*(?:=|;)/);
      const member = propMatch || fieldMatch;
      if (member) {
        const name = member[2];
        const prev = previousNonEmpty(lines, i);
        if (!isCommentLine(prev.trim)) {
          const target = findInsertBeforeAttributes(lines, i);
          if (!hasCommentAt(lines, additions, target)) {
            const kindText = propMatch ? '属性' : '字段';
            additions.set(target, withIndent(lines[target], ['/// <summary>', `/// ${name} ${kindText}：${translate(name) || name}`, '/// </summary>']));
          }
        }
      }
    }
  }

  if (!changed.length && !additions.size) return;
  const output = [];
  if (changed.length) output.push(...changed);
  for (let i = 0; i < lines.length; i++) {
    if (additions.has(i)) output.push(...additions.get(i));
    output.push(lines[i]);
  }
  const result = output.join(text.includes('\r\n') ? '\r\n' : '\n');
  if (result !== text) {
    writeFilePreserveBom(file, result, original.hasBom);
    hits.cs++;
  }
}

function methodComment(name) {
  const zh = translate(name);
  return zh ? `${methodCommentLabel(zh)}` : `${name} 的业务/交互处理`;
}

function methodCommentLabel(zh) {
  return zh;
}

function enrichVue(file) {
  const relative = getRelative(file);
  const original = readFilePreserveBom(file);
  const text = original.text;
  if (!text.trim()) return;
  const lines = text.split(/\r?\n/);
  const output = [];
  if (!text.slice(0, 200).includes('页面/组件说明：')) {
    output.push(
      '<!--',
      `  页面/组件说明：${relative}`,
      `  功能概述：${moduleDesc(relative)}（负责模板展示、脚本状态管理、接口调用与用户交互处理）。`,
      '-->',
    );
  }
  let inScript = false;
  let scriptHeaderAdded = false;
  let inMultiLineComment = false;
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    const trim = line.trim();
    if (!inScript && /^<script(?:\s|>)/.test(trim)) {
      inScript = true;
      output.push(line);
      if (!scriptHeaderAdded) {
        const prevLine = output.length >= 2 ? output[output.length - 2] : '';
        if (!String(prevLine).includes('脚本逻辑')) {
          output.push('// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====');
        }
        scriptHeaderAdded = true;
      }
      continue;
    }
    if (inScript && trim.startsWith('</script>')) {
      inScript = false;
      output.push(line);
      continue;
    }
    if (inScript) {
      if (inMultiLineComment) {
        output.push(line);
        if (trim.includes('*/')) inMultiLineComment = false;
        continue;
      }
      if (trim.startsWith('/*')) {
        output.push(line);
        if (!trim.includes('*/')) inMultiLineComment = true;
        continue;
      }
      const fnMatch = line.match(/^(\s*)(?:async\s+)?function\s+([A-Za-z_]\w*)\s*\(/);
      const arrowMatch = line.match(/^(\s*)(?:export\s+)?const\s+([A-Za-z_]\w*)\s*=\s*(?:async\s*)?(?:\([^)]*\)|[A-Za-z_]\w*)\s*=>/);
      const stateMatch = line.match(/^(\s*)(?:const|let)\s+([A-Za-z_]\w*)\s*=\s*(?:reactive|ref|computed|shallowRef|watch|watchEffect)\s*\(/);
      const maybe = fnMatch || arrowMatch || stateMatch;
      if (maybe) {
        const prev = previousNonEmpty(output, output.length);
        if (!isCommentLine(prev.trim) && !prev.trim.startsWith('<!--')) {
          const name = maybe[2];
          if (stateMatch) {
            const zh = translate(name);
            output.push(`${maybe[1]}// 响应式状态/监听：${name}${zh ? '（' + zh + '）' : ''}`);
          } else {
            output.push(`${maybe[1]}// 方法说明：${name} —— ${methodComment(name)}`);
          }
        }
      }
    }
    output.push(line);
  }
  const result = output.join(text.includes('\r\n') ? '\r\n' : '\n');
  if (result !== text) {
    writeFilePreserveBom(file, result, original.hasBom);
    hits.vue++;
  }
}

function enrichJs(file) {
  const relative = getRelative(file);
  const original = readFilePreserveBom(file);
  const text = original.text;
  if (!text.trim()) return;
  const lines = text.split(/\r?\n/);
  const output = [];
  if (!text.slice(0, 200).includes('文件说明：')) {
    output.push(
      '/**',
      ` * 文件说明：${relative}`,
      ` * 功能概述：${moduleDesc(relative)}。`,
      ' */',
    );
  }
  let inMultiLineComment = false;
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    const trim = line.trim();
    if (inMultiLineComment) {
      output.push(line);
      if (trim.includes('*/')) inMultiLineComment = false;
      continue;
    }
    if (trim.startsWith('/*')) {
      output.push(line);
      if (!trim.includes('*/')) inMultiLineComment = true;
      continue;
    }
    const fnMatch = line.match(/^(\s*)(?:export\s+)?(?:async\s+)?function\s+([A-Za-z_]\w*)\s*\(/);
    const arrowMatch = line.match(/^(\s*)(?:export\s+)?const\s+([A-Za-z_]\w*)\s*=\s*(?:async\s*)?(?:\([^)]*\)|[A-Za-z_]\w*)\s*=>/);
    const factoryMatch = line.match(/^(\s*)(?:export\s+)?const\s+([A-Za-z_]\w*)\s*=\s*(?:defineStore|createRouter|createI18n|createApp|axios\.create)\s*\(/);
    const maybe = fnMatch || arrowMatch || factoryMatch;
    if (maybe) {
      const prev = previousNonEmpty(output, output.length);
      if (!isCommentLine(prev.trim)) {
        const name = maybe[2];
        const prefix = factoryMatch ? '初始化组件/模块' : '方法说明';
        output.push(`${maybe[1]}// ${prefix}：${name} —— ${methodComment(name)}`);
      }
    } else if (trim.startsWith('http.interceptors.request.use')) {
      const prev = previousNonEmpty(output, output.length);
      if (!isCommentLine(prev.trim)) output.push('// 请求拦截器：统一附加认证令牌、租户标识与请求处理逻辑');
    } else if (trim.startsWith('http.interceptors.response.use')) {
      const prev = previousNonEmpty(output, output.length);
      if (!isCommentLine(prev.trim)) output.push('// 响应拦截器：统一解析业务响应、处理登录过期与错误提示');
    } else if (trim.startsWith('export default')) {
      const prev = previousNonEmpty(output, output.length);
      if (!isCommentLine(prev.trim)) output.push('// 默认导出：模块入口配置');
    }
    output.push(line);
  }
  const result = output.join(text.includes('\r\n') ? '\r\n' : '\n');
  if (result !== text) {
    writeFilePreserveBom(file, result, original.hasBom);
    hits.js++;
  }
}

function walk(dir, filter, action) {
  if (!fs.existsSync(dir)) return;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (['node_modules', 'bin', 'obj', 'dist', 'unpackage', '.git'].includes(entry.name)) continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, filter, action);
    else if (filter(full)) action(full);
  }
}

walk(path.join(root, 'src', 'backend'), (f) => f.endsWith('.cs'), enrichCSharp);
walk(path.join(root, 'src', 'LunarXanadu.Frontend', 'src'), (f) => f.endsWith('.vue'), enrichVue);
walk(path.join(root, 'src', 'LunarXanadu.Frontend', 'src'), (f) => f.endsWith('.js'), enrichJs);
walk(path.join(root, 'mobile'), (f) => f.endsWith('.vue'), enrichVue);
walk(path.join(root, 'mobile'), (f) => f.endsWith('.js'), enrichJs);

console.log(`[comments] updated backend=${hits.cs} vue=${hits.vue} js=${hits.js}`);
