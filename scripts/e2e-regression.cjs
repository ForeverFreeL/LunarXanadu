const fs = require('fs');
const os = require('os');
const path = require('path');

const frontendDir = path.resolve(__dirname, '..', 'src', 'LunarXanadu.Frontend');
const { chromium } = require(path.join(frontendDir, 'node_modules', 'playwright-core'));
const JSZip = require(path.join(frontendDir, 'node_modules', 'jszip'));

const args = process.argv.slice(2);
function argValue(name, fallback) {
  const index = args.indexOf(name);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
}

const frontendUrl = argValue('--url', 'http://127.0.0.1:5173').replace(/\/$/, '');
const apiUrl = argValue('--api', 'http://localhost:5080').replace(/\/$/, '');

function detectBrowser() {
  const candidates =
    process.platform === 'win32'
      ? [
          process.env.BROWSER_PATH,
          'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
          'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
          'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
          'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
        ]
      : [
          process.env.BROWSER_PATH,
          '/usr/bin/google-chrome',
          '/usr/bin/chromium',
          '/usr/bin/chromium-browser',
          '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
        ];
  return candidates.filter(Boolean).find((candidate) => fs.existsSync(candidate));
}

const browserPath = detectBrowser();
if (!browserPath) {
  console.error('No Chromium-based browser found. Set BROWSER_PATH to Edge/Chrome executable.');
  process.exit(1);
}

let failed = 0;
function pass(name) {
  console.log(`[PASS] ${name}`);
}
function fail(name, detail = '') {
  console.error(`[FAIL] ${name}${detail ? ' ' + detail : ''}`);
  failed++;
}
function check(condition, name, detail = '') {
  if (condition) {
    pass(name);
  } else {
    fail(name, detail);
  }
}

// vxe-table 固定左右列会拆分为多个 tbody 分表，同一业务行通过 rowid 属性关联；
// 本函数根据已定位到文本单元格的锚点行找到同 rowid 的全部行，再点击目标操作按钮或 data-testid 元素。
async function clickRowAction(page, anchorRow, action) {
  const rowid = await anchorRow.getAttribute('rowid');
  const scope = rowid ? page.locator(`tbody tr[rowid="${rowid}"]`) : anchorRow;
  if (typeof action === 'string' && action.startsWith('[')) {
    // 主表与固定列克隆表会渲染同名按钮，过滤可见元素后点击唯一可交互按钮
    await scope.locator(action).filter({ visible: true }).first().click();
    return;
  }
  await scope.getByRole('button', { name: action }).filter({ visible: true }).first().click();
}

(async () => {
  const browser = await chromium.launch({
    executablePath: browserPath,
    headless: true,
    args: ['--no-sandbox'],
  });
  const context = await browser.newContext();
  const page = await context.newPage();
  const errors = [];
  page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));
  page.on('console', (message) => {
    if (message.type() === 'error') {
      errors.push(`console: ${message.text()}`);
    }
  });

  await page.goto(`${frontendUrl}/`, { waitUntil: 'networkidle' });
  await page.waitForURL('**/login**', { timeout: 10000 });
  check(
    page.url().includes('/login') && page.url().includes('redirect='),
    'unauthenticated root redirects to login',
    page.url(),
  );

  await page.goto(`${frontendUrl}/dashboard`, { waitUntil: 'networkidle' });
  await page.waitForURL('**/login**', { timeout: 10000 });
  check(
    page.url().includes('/login') && page.url().includes('redirect='),
    'unauthenticated deep link redirects to login',
    page.url(),
  );

  await page.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
  check((await page.title()).includes('LunarXanadu'), 'login page title');
  check((await page.locator('input[placeholder="请输入验证码"]').count()) === 0, 'captcha hidden by default');
  check(
    (await page.locator('[data-testid="login-remember"]').count()) === 1,
    'remember password checkbox rendered',
  );

  await page.locator('[data-testid="login-theme-toggle"]').click();
  await page.waitForTimeout(300);
  check(
    (await page.evaluate(() => document.documentElement.dataset.theme)) === 'dark',
    'login dark mode toggle',
  );
  await page.locator('[data-testid="login-theme-toggle"]').click();
  await page.waitForTimeout(200);
  await page.locator('[data-testid="login-locale"]').click();
  await page.waitForTimeout(300);
  check(
    (await page.locator('.login-header p').innerText()).includes('Self-developed'),
    'login language toggle to English',
  );
  await page.locator('[data-testid="login-locale"]').click();
  await page.waitForTimeout(300);
  check(
    (await page.locator('.login-header p').innerText()).includes('自研通用权限开发框架'),
    'login language restored to Chinese',
  );

  await page.locator('input').nth(0).fill('admin');
  await page.locator('input[type="password"]').fill('Admin@123456');
  await page.locator('[data-testid="login-remember"]').click();
  await page.locator('form button[type="submit"]').first().click();
  await page.waitForURL('**/dashboard', { timeout: 15000 });
  await page.waitForTimeout(1200);

  const dashboardText = await page.locator('body').innerText();
  check(
    dashboardText.includes('用户总数') &&
      dashboardText.includes('职位总数') &&
      dashboardText.includes('菜单与按钮'),
    'dashboard statistics rendered',
  );
  check(
    (await page.locator('[data-testid="dashboard-chart"] canvas').count()) > 0 &&
      (await page.locator('[data-testid="recent-login-table"]').count()) === 1,
    'dashboard ECharts and vxe-table rendered',
  );
  const layoutFixedCheck = await page.evaluate(() => {
    const layout = document.querySelector('.layout');
    const sider = document.querySelector('.sider');
    const content = document.querySelector('.content');
    if (!layout || !sider || !content) {
      return false;
    }
    return (
      Math.abs(layout.getBoundingClientRect().height - window.innerHeight) < 2 &&
      Math.abs(sider.getBoundingClientRect().height - window.innerHeight) < 2 &&
      getComputedStyle(content).overflowY === 'auto'
    );
  });
  check(layoutFixedCheck, 'sider stays fixed while content scrolls independently');
  check(
    dashboardText.includes('系统管理') &&
      dashboardText.includes('日志管理') &&
      dashboardText.includes('系统监控') &&
      dashboardText.includes('消息中心') &&
      dashboardText.includes('小工具') &&
      dashboardText.includes('数据大屏') &&
      dashboardText.includes('关于项目'),
    'dynamic sidebar menus rendered',
  );
  // 记住密码：勾选后登录成功以 AES-GCM 加密保存凭据，localStorage 不出现明文密码或账号
  const rememberedRecord = await page.evaluate(() => localStorage.getItem('lunarxanadu_remember_credentials'));
  check(
    !!rememberedRecord &&
      rememberedRecord.includes('"v":1') &&
      !rememberedRecord.includes('Admin@123456') &&
      !rememberedRecord.includes('"account"'),
    'remembered password stored as ciphertext',
    rememberedRecord ? rememberedRecord.slice(0, 80) : 'null',
  );
  // 清除登录令牌模拟重新打开登录页，验证自动回填账号密码并保持“记住密码”勾选
  await page.evaluate(() => {
    localStorage.removeItem('lunarxanadu_access_token');
    localStorage.removeItem('lunarxanadu_refresh_token');
    localStorage.removeItem('lunarxanadu_tenant_id');
  });
  await page.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
  await page
    .waitForFunction(
      () => document.querySelector('[data-testid="login-remember"]')?.checked === true,
      { timeout: 5000 },
    )
    .catch(() => {});
  await page.waitForTimeout(300);
  const restoredAccount = await page.locator('input').nth(0).inputValue();
  const restoredPassword = await page.locator('input[type="password"]').inputValue();
  const restoredChecked = await page.locator('[data-testid="login-remember"]').isChecked();
  check(
    restoredAccount === 'admin' && restoredPassword === 'Admin@123456' && restoredChecked,
    'remembered credentials restored on login page',
    `account=${restoredAccount} checked=${restoredChecked}`,
  );
  // 使用回填凭据重新登录，继续后续页面回归
  await page.locator('form button[type="submit"]').first().click();
  await page.waitForURL('**/dashboard', { timeout: 15000 });
  await page.waitForTimeout(1000);
  // 系统管理一级目录下按业务功能分为五个二级目录，默认折叠，点击一级与二级目录可展开对应页面菜单
  await page.locator('.sider-menu .ant-menu-submenu-title', { hasText: '系统管理' }).click();
  await page.waitForTimeout(300);
  await page.locator('.sider-menu .ant-menu-submenu-title', { hasText: '权限与组织' }).click();
  await page.waitForTimeout(300);
  check(
    (await page.locator('.sider-menu .ant-menu-item', { hasText: '用户管理' }).count()) > 0,
    'system management grouped submenus expand',
  );

  const routes = [
    ['/system/user', '用户管理'],
    ['/system/role', '角色管理'],
    ['/system/menu', '菜单管理'],
    ['/system/org', '机构管理'],
    ['/system/position', '职位管理'],
    ['/system/dict', '字典管理'],
    ['/system/config', '系统配置'],
    ['/system/file', '文件管理'],
    ['/log/login', '登录日志'],
    ['/log/operation', '操作日志'],
    ['/system/codegen', '代码生成'],
    ['/system/notice', '公告管理'],
    ['/system/job', '定时任务'],
    ['/system/sensitive', '敏感词管理'],
    ['/system/email', '邮件发送'],
    ['/system/email-template', '邮件模板'],
    ['/system/sms', '短信发送'],
    ['/system/robot', '机器人通知'],
    ['/system/form', '在线表单'],
    ['/system/doc', '文档中心'],
    ['/system/pay', '支付管理'],
    ['/system/print', '打印模板'],
    ['/system/ecosystem', '生态集成'],
    ['/system/api-key', '开放平台'],
    ['/system/plugin-market', '插件市场'],
    ['/system/db-view', '数据库视图'],
    ['/system/contacts', '企业通讯录'],
    ['/approval/flow', '审批流程'],
    ['/approval/instance', '审批中心'],
    ['/approval/start', '发起流程'],
    ['/approval/mine', '我发起的'],
    ['/approval/todo', '待办任务'],
    ['/approval/done', '已办任务'],
    ['/approval/cc', '抄送我的'],
    ['/screen', '数据大屏'],
    ['/system/ip-location', 'IP归属地'],
    ['/system/extension', '平台扩展'],
    ['/message', '消息中心'],
    ['/monitor/online', '在线用户'],
    ['/monitor/server', '服务监控'],
    ['/monitor/task', '后台任务'],
    ['/monitor/backup', '数据备份'],
    ['/monitor/event', '事件日志'],
    ['/tools', '小工具'],
    ['/log/archive', '日志归档'],
    ['/about', '关于项目'],
  ];

  for (const [route, title] of routes) {
    await page.goto(`${frontendUrl}${route}`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(500);
    const text = await page.locator('body').innerText();
    check(text.includes(title) && !page.url().endsWith('/404'), `route ${route}`);
  }

  // 顶部历史打开记录标签栏：展示已访问页面记录，并自动滚动保证当前新打开标签在可视区域内
  check(
    (await page.locator('[data-testid="route-history-tabs"] .history-tab').count()) > 1,
    'route history tabs show opened pages',
  );
  const activeHistoryTabVisible = await page.evaluate(() => {
    const bar = document.querySelector('[data-testid="route-history-tabs"]');
    const active = bar?.querySelector('.history-tab.is-active');
    if (!bar || !active) return false;
    const barRect = bar.getBoundingClientRect();
    const activeRect = active.getBoundingClientRect();
    return activeRect.left >= barRect.left - 1 && activeRect.right <= barRect.right + 1;
  });
  check(activeHistoryTabVisible, 'active route history tab scrolled into view');
  // 手动滚动：标签溢出时点击左滚动按钮应能向左滚动查看历史标签
  const routeTabsOverflow = await page
    .locator('[data-testid="route-history-tabs"]')
    .evaluate((el) => el.scrollWidth > el.clientWidth);
  check(routeTabsOverflow, 'route history tabs overflow manually scrollable');
  const scrollLeftBefore = await page.locator('[data-testid="route-history-tabs"]').evaluate((el) => el.scrollLeft);
  await page.locator('[data-testid="route-tabs-scroll-left"]').click();
  await page.waitForTimeout(500);
  const scrollLeftAfter = await page.locator('[data-testid="route-history-tabs"]').evaluate((el) => el.scrollLeft);
  check(scrollLeftAfter < scrollLeftBefore, 'manual scroll button scrolls route history tabs');
  // 顶部菜单搜索：输入关键字显示匹配菜单下拉项，点击后在当前页面跳转
  await page.locator('[data-testid="menu-search-input"]').fill('用户管理');
  await page.waitForTimeout(300);
  check(
    (await page.locator('[data-testid="menu-search-item-/system/user"]').count()) === 1,
    'menu search shows matched menu',
  );
  await page.locator('[data-testid="menu-search-item-/system/user"]').click();
  await page.waitForURL('**/system/user', { timeout: 5000 });
  check(page.url().includes('/system/user'), 'menu search navigates in current page');

  await page.goto(`${frontendUrl}/system/position`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  const positionText = await page.locator('body').innerText();
  check(positionText.includes('系统管理员') && positionText.includes('普通员工'), 'seed positions visible');

  // 列宽自适应校验：职位管理页各业务列最小宽度总和小于桌面端表格容器宽度，
  // 默认应自动铺满容器（主表头列宽之和等于容器宽度），至少一列被拉伸，且操作列保持原固定宽度不被拉宽。
  await page.waitForTimeout(300);
  const positionAdaptive = await page.evaluate(() => {
    const main = document.querySelector('.app-data-table .vxe-table--main-wrapper');
    const headers = main ? [...main.querySelectorAll('.vxe-header--column')] : [];
    const widths = headers.map((header) => header.getBoundingClientRect().width);
    return {
      containerWidth: main ? main.clientWidth : 0,
      headerSum: widths.reduce((sum, width) => sum + width, 0),
      columnCount: widths.length,
      firstWidth: widths[0] || 0,
      actionWidth: widths[widths.length - 1] || 0,
    };
  });
  check(
    positionAdaptive.columnCount === 7 &&
      Math.abs(positionAdaptive.headerSum - positionAdaptive.containerWidth) <= 2 &&
      positionAdaptive.firstWidth > 180 &&
      Math.abs(positionAdaptive.actionWidth - 130) <= 1,
    'table columns adapt to container width and fill available space',
    JSON.stringify(positionAdaptive),
  );

  await page.getByRole('button', { name: /新增职位/ }).click();
  await page.waitForTimeout(400);
  check((await page.locator('.ant-modal').count()) > 0, 'position create modal opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

  await page.goto(`${frontendUrl}/system/file`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  check((await page.getByRole('button', { name: /上传文件/ }).count()) > 0, 'file upload button visible');
  check((await page.locator('[data-testid="file-folder-upload-trigger"]').count()) === 1, 'folder upload button visible');
  // 文件管理：上传 Markdown 文件后点击文件名打开预览弹窗，校验 Markdown 标题/列表/加粗渲染
  try {
    const mdContent = '# E2E Markdown 标题\n\n- 第一项\n\n**加粗文本**';
    await page.locator('.ant-upload input[type="file"]').setInputFiles({
      name: `e2e-preview-${Date.now()}.md`,
      mimeType: 'text/markdown',
      buffer: Buffer.from(mdContent, 'utf8'),
    });
    const mdRow = page.locator('tbody tr', { hasText: 'e2e-preview-' }).first();
    await mdRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    check((await mdRow.count()) > 0, 'markdown file uploaded via UI');
    await page.waitForTimeout(300);
    await clickRowAction(page, mdRow, '[data-testid="file-open"]');
    const previewModal = page.locator('.ant-modal:visible').last();
    await previewModal.locator('[data-testid="file-preview-markdown"]').waitFor({ state: 'visible', timeout: 8000 });
    const mdText = await previewModal.locator('[data-testid="file-preview-markdown"]').innerText();
    const mdHtml = await previewModal.locator('[data-testid="file-preview-markdown"]').innerHTML();
    check(
      mdText.includes('E2E Markdown 标题') && mdText.includes('第一项') && mdHtml.includes('<strong>加粗文本</strong>'),
      'markdown file preview rendered via UI',
      mdText.slice(0, 100),
    );
    await previewModal.locator('.ant-modal-close').click();
    await page.waitForTimeout(300);
  } catch (error) {
    fail('file preview UI scenario', error.message);
  }

  // 文件管理：文件夹上传（保留相对路径并跳过不支持类型）以及所有可上传类型的在线预览
  const fileTestRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'lx-e2e-files-'));
  try {
    // 打开指定表格行的在线预览并等待对应预览容器出现
    const openPreviewByRow = async (row, testId) => {
      await clickRowAction(page, row, '[data-testid="file-open"]');
      const modal = page.locator('.ant-modal:visible').last();
      await modal.locator(`[data-testid="${testId}"]`).waitFor({ state: 'visible', timeout: 10000 });
      return modal;
    };
    // 关闭预览弹窗并等待遮罩消失，避免影响下一次点击
    const closePreviewModal = async (modal) => {
      await modal.locator('.ant-modal-close').click();
      await modal.waitFor({ state: 'hidden', timeout: 5000 }).catch(() => {});
      await page.waitForTimeout(200);
    };
    // 通过单文件上传控件上传测试文件，返回文件列表中对应的行定位器
    const uploadSingle = async (payload, rowName) => {
      await page.locator('.ant-upload input[type="file"]').setInputFiles(payload);
      const row = page.locator('tbody tr', { hasText: rowName }).first();
      await row.waitFor({ state: 'visible', timeout: 10000 }).catch(() => {});
      await page.waitForTimeout(150);
      return row;
    };
    // 生成最小 docx 测试文档（标题与加粗段落）
    const buildDocxBuffer = async () => {
      const zip = new JSZip();
      zip.file(
        '[Content_Types].xml',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>',
      );
      zip.file(
        '_rels/.rels',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>',
      );
      zip.file(
        'word/document.xml',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>E2E 文档标题</w:t></w:r></w:p><w:p><w:r><w:rPr><w:b/></w:rPr><w:t>加粗文档</w:t></w:r></w:p></w:body></w:document>',
      );
      return zip.generateAsync({ type: 'nodebuffer' });
    };
    // 生成最小 xlsx 测试工作簿（Sheet1 含一个中文文本单元格）
    const buildXlsxBuffer = async () => {
      const zip = new JSZip();
      zip.file(
        '[Content_Types].xml',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>',
      );
      zip.file(
        '_rels/.rels',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>',
      );
      zip.file(
        'xl/workbook.xml',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>',
      );
      zip.file(
        'xl/_rels/workbook.xml.rels',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>',
      );
      zip.file(
        'xl/worksheets/sheet1.xml',
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>工作表预览值</t></is></c></row></sheetData></worksheet>',
      );
      return zip.generateAsync({ type: 'nodebuffer' });
    };
    // 生成最小 zip 测试压缩包（含一个文档条目）
    const buildZipBuffer = async () => {
      const zip = new JSZip();
      zip.file('docs/zip-entry.txt', '压缩包内文件内容');
      return zip.generateAsync({ type: 'nodebuffer' });
    };
    // 构造带正确 xref 偏移的最小 PDF，确保浏览器内置 PDF 查看器可以打开
    const buildPdfBuffer = () => {
      const stream = 'BT /F1 14 Tf 30 100 Td (E2E PDF Preview) Tj ET';
      const objects = [
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
        `<< /Length ${Buffer.byteLength(stream, 'latin1')} >>\nstream\n${stream}\nendstream`,
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
      ];
      let pdf = '%PDF-1.4\n';
      const offsets = [0];
      objects.forEach((body, index) => {
        offsets.push(Buffer.byteLength(pdf, 'latin1'));
        pdf += `${index + 1} 0 obj\n${body}\nendobj\n`;
      });
      const xrefOffset = Buffer.byteLength(pdf, 'latin1');
      pdf += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
      for (let i = 1; i <= objects.length; i += 1) {
        pdf += `${String(offsets[i]).padStart(10, '0')} 00000 n \n`;
      }
      pdf += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xrefOffset}\n%%EOF\n`;
      return Buffer.from(pdf, 'latin1');
    };

    // 文件夹上传：选择包含多级嵌套子目录与不支持类型文件的文件夹
    const folderRoot = path.join(fileTestRoot, '测试文件夹');
    const nestedDir = path.join(folderRoot, '子目录');
    const deepDir = path.join(nestedDir, '二级');
    fs.mkdirSync(deepDir, { recursive: true });
    fs.writeFileSync(path.join(nestedDir, 'folder-note.txt'), '文件夹上传文本内容', 'utf8');
    fs.writeFileSync(path.join(nestedDir, 'folder-note.md'), '# 文件夹 Markdown', 'utf8');
    fs.writeFileSync(path.join(deepDir, 'deep-note.txt'), '深层目录文本内容', 'utf8');
    fs.writeFileSync(path.join(folderRoot, 'skip-unsupported.exe'), 'not allowed', 'utf8');
    await page.locator('[data-testid="file-folder-input"]').setInputFiles(folderRoot);
    const folderTxtRow = page.locator('tbody tr', { hasText: 'folder-note.txt' }).first();
    await folderTxtRow.waitFor({ state: 'visible', timeout: 15000 }).catch(() => {});
    const folderMdRow = page.locator('tbody tr', { hasText: 'folder-note.md' }).first();
    await folderMdRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    const deepTxtRow = page.locator('tbody tr', { hasText: 'deep-note.txt' }).first();
    await deepTxtRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    const folderTxtText = (await folderTxtRow.count()) > 0 ? await folderTxtRow.innerText() : '';
    const deepTxtText = (await deepTxtRow.count()) > 0 ? await deepTxtRow.innerText() : '';
    check(
      (await folderTxtRow.count()) > 0 &&
        (await folderMdRow.count()) > 0 &&
        (await deepTxtRow.count()) > 0 &&
        folderTxtText.includes('测试文件夹/子目录') &&
        deepTxtText.includes('测试文件夹/子目录/二级'),
      'folder upload keeps relative path',
      `${folderTxtText.slice(0, 100)} ${deepTxtText.slice(0, 100)}`,
    );
    check(
      (await page.locator('tbody tr', { hasText: 'skip-unsupported.exe' }).count()) === 0,
      'folder upload skips unsupported file',
    );
    if ((await folderTxtRow.count()) > 0) {
      const folderPreview = await openPreviewByRow(folderTxtRow, 'file-preview-text');
      const folderPreviewText = await folderPreview.locator('[data-testid="file-preview-text"]').innerText();
      check(folderPreviewText.includes('文件夹上传文本内容'), 'folder uploaded text file preview via UI');
      await closePreviewModal(folderPreview);
    }

    // 目录树层级与筛选：校验多级目录节点渲染，点击子目录只显示该目录及下级文件，点击“全部文件”恢复列表
    const directoryTree = page.locator('[data-testid="file-directory-tree"]');
    const deepDirectoryRow = page.locator('.dir-row[data-path="测试文件夹/子目录/二级"]');
    await deepDirectoryRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    const directoryTreeText = await directoryTree.innerText().catch(() => '');
    check(
      directoryTreeText.includes('全部文件') &&
        directoryTreeText.includes('测试文件夹') &&
        directoryTreeText.includes('子目录') &&
        directoryTreeText.includes('二级'),
      'file directory tree renders nested levels',
      directoryTreeText.slice(0, 180),
    );
    const subDirectoryRow = page.locator('.dir-row[data-path="测试文件夹/子目录"]');
    if ((await subDirectoryRow.count()) > 0) {
      await subDirectoryRow.click();
      await page.waitForTimeout(600);
      const filteredFolderTxt = await page.locator('tbody tr', { hasText: 'folder-note.txt' }).count();
      const filteredDeepTxt = await page.locator('tbody tr', { hasText: 'deep-note.txt' }).count();
      const filteredMarkdown = await page.locator('tbody tr', { hasText: 'e2e-preview-' }).count();
      const filterTagVisible = await page.locator('[data-testid="file-directory-filter-tag"]').count();
      check(
        filteredFolderTxt > 0 && filteredDeepTxt > 0 && filteredMarkdown === 0 && filterTagVisible === 1,
        'file directory filter narrows list by subtree',
      );
      await page.locator('[data-testid="file-directory-all"]').click();
      await page.waitForTimeout(600);
      const restoredMarkdown = await page.locator('tbody tr', { hasText: 'e2e-preview-' }).count();
      const filterTagAfterAll = await page.locator('[data-testid="file-directory-filter-tag"]').count();
      check(
        restoredMarkdown > 0 && filterTagAfterAll === 0,
        'file directory all restores full list',
      );
    }

    // 图片预览
    const imageName = `e2e-image-${Date.now()}.png`;
    const imageRow = await uploadSingle(
      {
        name: imageName,
        mimeType: 'image/png',
        buffer: Buffer.from(
          'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
          'base64',
        ),
      },
      imageName,
    );
    check((await imageRow.count()) > 0, 'image file uploaded via UI');
    if ((await imageRow.count()) > 0) {
      const imageModal = await openPreviewByRow(imageRow, 'file-preview-image-wrap');
      await page.waitForTimeout(200);
      const imageLoaded = await imageModal
        .locator('img.file-preview-image')
        .evaluate((img) => img.complete && img.naturalWidth > 0);
      check(imageLoaded, 'image file preview rendered via UI');
      await closePreviewModal(imageModal);
    }

    // PDF 预览
    const pdfName = `e2e-pdf-${Date.now()}.pdf`;
    const pdfRow = await uploadSingle(
      { name: pdfName, mimeType: 'application/pdf', buffer: buildPdfBuffer() },
      pdfName,
    );
    check((await pdfRow.count()) > 0, 'pdf file uploaded via UI');
    if ((await pdfRow.count()) > 0) {
      const pdfModal = await openPreviewByRow(pdfRow, 'file-preview-pdf');
      check((await pdfModal.locator('iframe.file-preview-pdf').count()) === 1, 'pdf file preview rendered via UI');
      await closePreviewModal(pdfModal);
    }

    // CSV 预览
    const csvName = `e2e-csv-${Date.now()}.csv`;
    const csvRow = await uploadSingle(
      { name: csvName, mimeType: 'text/csv', buffer: Buffer.from('名称,金额\n测试,99', 'utf8') },
      csvName,
    );
    check((await csvRow.count()) > 0, 'csv file uploaded via UI');
    if ((await csvRow.count()) > 0) {
      const csvModal = await openPreviewByRow(csvRow, 'file-preview-csv');
      const csvText = await csvModal.locator('[data-testid="file-preview-csv"]').innerText();
      check(csvText.includes('测试') && csvText.includes('99'), 'csv file preview rendered via UI');
      await closePreviewModal(csvModal);
    }

    // DOCX 文档预览
    const docxName = `e2e-docx-${Date.now()}.docx`;
    const docxRow = await uploadSingle(
      {
        name: docxName,
        mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
        buffer: await buildDocxBuffer(),
      },
      docxName,
    );
    check((await docxRow.count()) > 0, 'docx file uploaded via UI');
    if ((await docxRow.count()) > 0) {
      const docxModal = await openPreviewByRow(docxRow, 'file-preview-doc');
      const docHtml = await docxModal.locator('[data-testid="file-preview-doc"]').innerHTML();
      check(
        docHtml.includes('E2E 文档标题') && docHtml.includes('<strong>加粗文档</strong>'),
        'docx document preview rendered via UI',
      );
      await closePreviewModal(docxModal);
    }

    // XLSX 工作簿预览
    const xlsxName = `e2e-xlsx-${Date.now()}.xlsx`;
    const xlsxRow = await uploadSingle(
      {
        name: xlsxName,
        mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
        buffer: await buildXlsxBuffer(),
      },
      xlsxName,
    );
    check((await xlsxRow.count()) > 0, 'xlsx file uploaded via UI');
    if ((await xlsxRow.count()) > 0) {
      const xlsxModal = await openPreviewByRow(xlsxRow, 'file-preview-sheets');
      const xlsxText = await xlsxModal.locator('[data-testid="file-preview-sheets"]').innerText();
      check(
        xlsxText.includes('工作表预览值') && xlsxText.includes('Sheet1'),
        'xlsx workbook preview rendered via UI',
      );
      await closePreviewModal(xlsxModal);
    }

    // XLS 旧格式工作簿预览（夹具文件）
    const xlsName = `e2e-xls-${Date.now()}.xls`;
    const xlsRow = await uploadSingle(
      {
        name: xlsName,
        mimeType: 'application/vnd.ms-excel',
        buffer: fs.readFileSync(path.join(__dirname, 'fixtures', 'preview-sample.xls')),
      },
      xlsName,
    );
    check((await xlsRow.count()) > 0, 'xls file uploaded via UI');
    if ((await xlsRow.count()) > 0) {
      const xlsModal = await openPreviewByRow(xlsRow, 'file-preview-sheets');
      const xlsText = await xlsModal.locator('[data-testid="file-preview-sheets"]').innerText();
      check(xlsText.includes('Provinces in China'), 'legacy xls workbook preview rendered via UI');
      await closePreviewModal(xlsModal);
    }

    // DOC 旧格式文档预览（夹具文件）
    const docName = `e2e-doc-${Date.now()}.doc`;
    const docRow = await uploadSingle(
      {
        name: docName,
        mimeType: 'application/msword',
        buffer: fs.readFileSync(path.join(__dirname, 'fixtures', 'preview-sample.doc')),
      },
      docName,
    );
    check((await docRow.count()) > 0, 'doc file uploaded via UI');
    if ((await docRow.count()) > 0) {
      const docModal = await openPreviewByRow(docRow, 'file-preview-text');
      const docText = await docModal.locator('[data-testid="file-preview-text"]').innerText();
      check(docText.includes('quick brown fox'), 'legacy doc document preview rendered via UI');
      await closePreviewModal(docModal);
    }

    // ZIP 压缩包预览
    const zipName = `e2e-zip-${Date.now()}.zip`;
    const zipRow = await uploadSingle(
      { name: zipName, mimeType: 'application/zip', buffer: await buildZipBuffer() },
      zipName,
    );
    check((await zipRow.count()) > 0, 'zip file uploaded via UI');
    if ((await zipRow.count()) > 0) {
      const zipModal = await openPreviewByRow(zipRow, 'file-preview-archive');
      const zipText = await zipModal.locator('[data-testid="file-preview-archive"]').innerText();
      check(zipText.includes('docs/zip-entry.txt'), 'zip archive preview rendered via UI');
      await closePreviewModal(zipModal);
    }

    // RAR 压缩包预览（夹具文件）
    const rarName = `e2e-rar-${Date.now()}.rar`;
    const rarRow = await uploadSingle(
      {
        name: rarName,
        mimeType: 'application/vnd.rar',
        buffer: fs.readFileSync(path.join(__dirname, 'fixtures', 'preview-sample.rar')),
      },
      rarName,
    );
    check((await rarRow.count()) > 0, 'rar file uploaded via UI');
    if ((await rarRow.count()) > 0) {
      const rarModal = await openPreviewByRow(rarRow, 'file-preview-archive');
      const rarText = await rarModal.locator('[data-testid="file-preview-archive"]').innerText();
      check(rarText.includes('large.bin'), 'rar archive preview rendered via UI');
      await closePreviewModal(rarModal);
    }
  } catch (error) {
    fail('all file types preview and folder upload UI scenario', error.message);
  } finally {
    fs.rmSync(fileTestRoot, { recursive: true, force: true });
  }

  await page.goto(`${frontendUrl}/system/user`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  check(
    (await page.locator('[data-testid="user-export"]').count()) === 1 &&
      (await page.locator('[data-testid="user-import"]').count()) === 1,
    'user export/import buttons visible',
  );
  // 页面操作按钮布局校验：导出/导入按钮位于 vxe 表格工具栏左侧自定义按钮插槽内
  const userToolbarButtons = page.locator('.app-data-table .vxe-toolbar .vxe-buttons--wrapper');
  check(
    (await userToolbarButtons.locator('[data-testid="user-export"]').count()) === 1 &&
      (await userToolbarButtons.locator('[data-testid="user-import"]').count()) === 1,
    'page action buttons moved into table toolbar left',
  );
  // 左侧自定义按钮实际包裹在 .vxe-button--item-wrapper 中，校验其计算样式存在 12px 间距
  const userToolbarGap = await page
    .locator('.app-data-table .vxe-toolbar .vxe-button--item-wrapper')
    .first()
    .evaluate((el) => getComputedStyle(el).gap);
  check(userToolbarGap === '12px', 'table toolbar left action buttons have 12px spacing');
  // 表格操作列按钮不应在列宽充足时换行：跳过仅展示“全局超级管理员”标签的只读行，取第一条含操作按钮的可见操作列验证按钮顶部坐标一致
  const userActionButtonTops = await page
    .locator('.app-data-table tbody .table-actions')
    .filter({ visible: true })
    .evaluateAll((rows) => {
      const row = rows.find((item) => item.querySelectorAll('.ant-btn').length > 0);
      return row ? Array.from(row.querySelectorAll('.ant-btn')).map((button) => Math.round(button.getBoundingClientRect().top)) : [];
    });
  check(
    userActionButtonTops.length > 0 && new Set(userActionButtonTops).size === 1,
    'user table action buttons stay on one line',
  );
  await page.getByRole('button', { name: /新增用户/ }).click();
  await page.waitForTimeout(500);
  const userModalText = await page.locator('.ant-modal').first().innerText();
  check(userModalText.includes('职位') && userModalText.includes('角色'), 'user modal contains role and position fields');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

  await page.goto(`${frontendUrl}/system/role`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);

  // 角色编码规则：为角色管理菜单配置 sys_role.code 规则，验证新增时编码输入框禁用并由后端自动生成编码
  const roleCodeRuleConfigured = await page.evaluate(async ({ baseApi }) => {
    const token = localStorage.getItem('lunarxanadu_access_token');
    const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
    const treeRes = await fetch(`${baseApi}/api/system/menus/tree?includeButtons=false`, { headers }).then((res) => res.json());
    const findMenu = (nodes) => {
      for (const node of nodes || []) {
        if (node.path === '/system/role') return node;
        const found = findMenu(node.children);
        if (found) return found;
      }
      return null;
    };
    const node = findMenu(treeRes?.data || []);
    if (!node) return false;
    const res = await fetch(`${baseApi}/api/system/menus/${node.id}`, {
      method: 'PUT',
      headers,
      body: JSON.stringify({
        parentId: node.parentId,
        name: node.name,
        type: node.type,
        path: node.path,
        component: node.component,
        permissionCode: node.permissionCode,
        icon: node.icon,
        sort: node.sort,
        visible: node.visible,
        keepAlive: node.keepAlive,
        isExternal: node.isExternal,
        status: node.status,
        remark: node.remark,
        codeTable: 'sys_role',
        codeField: 'code',
        codeFields: ['code'],
        codeRule: '{yyyyMMdd}{seq:4}',
      }),
    }).then((r) => r.json());
    return res?.code === 200;
  }, { baseApi: apiUrl });
  check(roleCodeRuleConfigured, 'role menu code rule configured');
  await page.reload({ waitUntil: 'networkidle' });
  await page.waitForTimeout(600);
  await page.getByRole('button', { name: /新增角色/ }).first().click();
  await page.locator('.ant-modal:visible').waitFor({ state: 'visible', timeout: 5000 });
  await page.waitForTimeout(300);
  const roleCodeInput = page.locator('[data-testid="role-code-input"]');
  check(
    await roleCodeInput.isDisabled() && (await page.locator('[data-testid="role-code-rule-tip"]').count()) === 1,
    'role code input disabled by code rule',
  );
  await page.locator('.ant-modal:visible input').nth(1).fill('E2E 自动编码角色');
  // 所属机构为角色必填绑定字段：打开机构树下拉并选择第一个可选机构后再提交
  await page.locator('[data-testid="role-org-select"]').click();
  await page.locator('.ant-select-tree-node-content-wrapper').first().waitFor({ state: 'visible', timeout: 5000 });
  await page.locator('.ant-select-tree-node-content-wrapper').first().click();
  await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
  await page.waitForTimeout(900);
  const roleRow = page.locator('tbody tr', { hasText: 'E2E 自动编码角色' }).first();
  const roleRowText = (await roleRow.count()) > 0 ? await roleRow.innerText() : '';
  const generatedRoleCodeMatch = roleRowText.match(/\d{12}/);
  check(!!generatedRoleCodeMatch, 'role created with auto generated code');
  // 编辑角色时编码保持不变：接口传入不同编码后仍应保留原自动生成编码，并在验证后删除临时角色
  const roleCodeUnchanged = await page.evaluate(async ({ baseApi, roleName, code }) => {
    const token = localStorage.getItem('lunarxanadu_access_token');
    const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
    const listRes = await fetch(
      `${baseApi}/api/system/roles?pageIndex=1&pageSize=10&keyword=${encodeURIComponent(roleName)}`,
      { headers },
    ).then((res) => res.json());
    const role = (listRes?.data?.items || []).find((item) => item.name === roleName);
    if (!role) return false;
    const updateRes = await fetch(`${baseApi}/api/system/roles/${role.id}`, {
      method: 'PUT',
      headers,
      body: JSON.stringify({
        code: 'hacked_code',
        name: roleName,
        orgId: role.orgId,
        sort: role.sort,
        status: 1,
        dataScope: 1,
        dataScopeOrgIds: [],
        remark: null,
      }),
    }).then((res) => res.json());
    if (updateRes?.code !== 200) return false;
    const detailRes = await fetch(`${baseApi}/api/system/roles/${role.id}`, { headers }).then((res) => res.json());
    await fetch(`${baseApi}/api/system/roles/${role.id}`, { method: 'DELETE', headers });
    return detailRes?.data?.code === code;
  }, { baseApi: apiUrl, roleName: 'E2E 自动编码角色', code: generatedRoleCodeMatch ? generatedRoleCodeMatch[0] : '' });
  check(roleCodeUnchanged, 'role code unchanged on edit');
  await page.reload({ waitUntil: 'networkidle' });
  await page.waitForTimeout(600);

  // vxe 表格工具栏：验证业务表格统一具备刷新、导入、导出、打印、放大与列设置按钮
  const roleToolbar = page.locator('.app-data-table .vxe-toolbar').first();
  const roleToolTitles = await roleToolbar
    .locator('button')
    .evaluateAll((nodes) => nodes.map((node) => node.getAttribute('title')).filter(Boolean));
  check(
    ['刷新', '导入', '导出', '打印', '全屏', '个性化设置'].every((title) => roleToolTitles.includes(title)),
    'vxe table toolbar renders built-in tools',
  );
  // 验证放大功能：点击全屏后 vxe-grid 进入最大化状态，按 Esc 可恢复原始布局
  await roleToolbar.locator('button[title="全屏"]').first().click();
  await page.waitForTimeout(300);
  check((await page.locator('.app-data-table .vxe-grid.is--maximize').count()) === 1, 'vxe table zoom maximizes grid');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(300);
  check((await page.locator('.app-data-table .vxe-grid.is--maximize').count()) === 0, 'vxe table zoom restores via escape');
  // 验证导出面板：点击导出后打开 vxe 内置导出配置面板（含 XLSX 类型选项）
  await roleToolbar.locator('button[title="导出"]').first().click();
  await page.waitForTimeout(400);
  check((await page.locator('.vxe-table-export--panel').count()) > 0, 'vxe table export dialog opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(300);
  // 验证导入面板：点击导入后打开 vxe 内置导入配置面板，可上传 CSV/XLSX 等文件
  await roleToolbar.locator('button[title="导入"]').first().click();
  await page.waitForTimeout(400);
  check((await page.locator('.vxe-table-import-popup-wrapper').count()) > 0, 'vxe table import dialog opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(300);

  await page.getByRole('button', { name: /分配菜单/ }).first().click();
  await page.waitForTimeout(900);
  check((await page.locator('.ant-modal .ant-tree').count()) > 0, 'role assign menu tree opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

  // 菜单管理：主列表仅展示目录与页面（按钮不单独占行），按钮权限在页面编辑弹窗内维护
  await page.goto(`${frontendUrl}/system/menu`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(700);
  const menuTableText = await page.locator('.app-data-table').first().innerText();
  check(
    menuTableText.includes('用户管理') && !menuTableText.includes('新增用户'),
    'menu management main list hides button rows',
  );
  // 路由路径链接：页面菜单的路径渲染为可点击链接，点击后在当前页面直接跳转到对应功能页面
  const userPathLink = page.locator('a.menu-path-link', { hasText: '/system/user' }).first();
  check(
    (await userPathLink.count()) === 1 && (await userPathLink.getAttribute('target')) === null,
    'menu path link configured',
  );
  await userPathLink.click();
  await page.waitForURL('**/system/user', { timeout: 5000 });
  check(page.url().includes('/system/user'), 'menu path link navigates in current page');
  await page.goto(`${frontendUrl}/system/menu`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(700);
  const userMenuRow = page.locator('tbody tr', { hasText: '用户管理' }).first();
  await clickRowAction(page, userMenuRow, '编辑');
  await page.locator('[data-testid="menu-tab-basic"]').waitFor({ state: 'visible', timeout: 5000 });
  check((await page.locator('.ant-modal').count()) > 0, 'menu edit modal uses tabbed layout');
  // 菜单图标选择器：点击触发框打开图标选择面板并直接点选图标，无需手动输入图标组件代码
  await page.locator('[data-testid="menu-icon-picker"]').click();
  await page.locator('[data-testid="icon-picker-item-UserOutlined"]').waitFor({ state: 'visible', timeout: 5000 });
  check(true, 'menu icon picker opens with icon grid');
  await page.locator('[data-testid="icon-picker-item-UserOutlined"]').click();
  await page.waitForTimeout(300);
  check(
    (await page.locator('[data-testid="menu-icon-picker"]').innerText()).includes('UserOutlined'),
    'menu icon picker selects icon by click',
  );
  await page.locator('[data-testid="menu-tab-buttons"]').click();
  await page.locator('[data-testid="menu-buttons-editor"]').waitFor({ state: 'visible', timeout: 5000 });
  await page.waitForTimeout(500);
  check(
    (await page.locator('[data-testid="menu-buttons-editor"] [data-testid^="menu-button-row-"]').count()) > 0,
    'page edit modal shows embedded buttons',
  );
  // 菜单编码规则标签页：展示数据表选择表格，选中表后加载字段表格，按所选字段生成可自定义规则并测试预览
  await page.locator('[data-testid="menu-tab-code-rule"]').click();
  await page.locator('[data-testid="menu-code-rule-panel"]').waitFor({ state: 'visible', timeout: 5000 });
  await page.waitForTimeout(700);
  const codeRuleTableRows = page.locator('[data-testid="menu-code-rule-tables"] tbody tr');
  check((await codeRuleTableRows.count()) > 0, 'menu code rule table list rendered');
  check(
    (await page.locator('[data-testid="menu-code-rule-tables"]').innerText()).includes('表注释'),
    'menu code rule tables show comments',
  );
  await codeRuleTableRows.first().click();
  await page.waitForTimeout(700);
  const codeRuleFieldRows = page.locator('[data-testid="menu-code-rule-fields"] tbody tr');
  check((await codeRuleFieldRows.count()) > 0, 'menu code rule field list rendered after selecting table');
  check(
    (await page.locator('[data-testid="menu-code-rule-fields"]').innerText()).includes('字段注释'),
    'menu code rule fields show comments',
  );
  await codeRuleFieldRows.first().click();
  await page.locator('[data-testid="menu-code-rule-generate"]').click();
  await page.waitForTimeout(300);
  const generatedCodeRule = await page.locator('[data-testid="menu-code-rule-input"]').inputValue();
  check(
    generatedCodeRule.includes('{') && generatedCodeRule.includes('{seq:4}'),
    'menu code rule generated from selected fields',
  );
  await page.locator('[data-testid="menu-code-rule-preview"]').click();
  await page.locator('[data-testid="menu-code-rule-preview-result"]').waitFor({ state: 'visible', timeout: 6000 });
  check(
    (await page.locator('[data-testid="menu-code-rule-preview-result"]').innerText()).includes('示例'),
    'menu code rule preview generated',
  );
  // 保存菜单后重新编辑，校验编码规则随菜单持久化并在弹窗中回显
  await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
  await page.waitForTimeout(900);
  const reopenedMenuRow = page.locator('tbody tr', { hasText: '用户管理' }).first();
  await clickRowAction(page, reopenedMenuRow, '编辑');
  await page.locator('[data-testid="menu-tab-code-rule"]').click();
  await page.locator('[data-testid="menu-code-rule-panel"]').waitFor({ state: 'visible', timeout: 5000 });
  await page.waitForTimeout(800);
  const restoredCodeRule = await page.locator('[data-testid="menu-code-rule-input"]').inputValue();
  check(restoredCodeRule === generatedCodeRule && restoredCodeRule.length > 0, 'menu code rule saved and restored');
  // 菜单数据绑定：添加主表与表体绑定，选择数据表/关联字段并加载字段预览，保存后重新打开确认绑定已持久化
  await page.locator('[data-testid="menu-tab-data-binding"]').click();
  await page.locator('[data-testid="menu-data-binding-panel"]').waitFor({ state: 'visible', timeout: 5000 });
  if ((await page.locator('[data-testid="menu-data-binding-row-0"]').count()) === 0) {
    await page.locator('[data-testid="menu-data-binding-add"]').click();
    await page.locator('[data-testid="menu-data-binding-row-0"]').waitFor({ state: 'visible', timeout: 5000 });
  }
  await page.locator('[data-testid="menu-data-source-type"]').click();
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: '数据表' })
    .first()
    .click();
  await page.waitForTimeout(400);
  await page.locator('[data-testid="menu-data-source-name"]').click();
  await page.locator('[data-testid="menu-data-source-name"] input').fill('sys_user');
  await page.waitForTimeout(400);
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: 'sys_user' })
    .first()
    .click();
  await page.waitForTimeout(700);
  check(
    (await page.locator('[data-testid="menu-data-source-fields"] tbody tr').count()) > 0 &&
      (await page.locator('[data-testid="menu-data-source-fields"]').innerText()).includes('字段名'),
    'menu data binding previews fields',
  );
  // 添加表体绑定：主表 sys_user 与表体 sys_user_role 通过 id = user_id 关联
  await page.locator('[data-testid="menu-data-binding-add"]').click();
  const detailBindingRow = page.locator('[data-testid="menu-data-binding-row-1"]');
  await detailBindingRow.waitFor({ state: 'visible', timeout: 5000 });
  await detailBindingRow.locator('[data-testid="menu-data-source-type-1"]').click();
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: '数据表' })
    .first()
    .click();
  await page.waitForTimeout(400);
  await detailBindingRow.locator('[data-testid="menu-data-source-name-1"]').click();
  await detailBindingRow.locator('[data-testid="menu-data-source-name-1"] input').fill('sys_user_role');
  await page.waitForTimeout(400);
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: 'sys_user_role' })
    .first()
    .click();
  await page.waitForTimeout(700);
  await detailBindingRow.locator('[data-testid="menu-data-binding-master-field-1"]').click();
  await page.waitForTimeout(300);
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: /^id/ })
    .first()
    .click();
  await page.waitForTimeout(300);
  await detailBindingRow.locator('[data-testid="menu-data-binding-detail-field-1"]').click();
  await page.waitForTimeout(300);
  await page
    .locator('.ant-select-dropdown:visible .ant-select-item-option')
    .filter({ hasText: /^user_id/ })
    .first()
    .click();
  await page.waitForTimeout(300);
  await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
  await page.waitForTimeout(900);
  const boundMenuRow = page.locator('tbody tr', { hasText: '用户管理' }).first();
  await clickRowAction(page, boundMenuRow, '编辑');
  await page.locator('[data-testid="menu-tab-data-binding"]').click();
  await page.locator('[data-testid="menu-data-binding-panel"]').waitFor({ state: 'visible', timeout: 5000 });
  await page.waitForTimeout(700);
  const restoredBindingText = await page.locator('[data-testid="menu-data-binding-panel"]').innerText();
  check(
    restoredBindingText.includes('sys_user') && restoredBindingText.includes('sys_user_role'),
    'menu data binding saved and restored',
  );
  check(
    restoredBindingText.includes('user_id'),
    'menu detail binding relation saved and restored',
    restoredBindingText.slice(0, 200).replace(/\s+/g, ' '),
  );
  // 页面选项“是否软删除”：基本信息页选项区展示软删除开关，切换保存后重新编辑回显为开启，并恢复关闭
  await page.locator('[data-testid="menu-tab-basic"]').click();
  const softDeleteSwitch = page.locator('[data-testid="menu-soft-delete-switch"]:visible');
  check((await softDeleteSwitch.count()) === 1, 'menu soft delete option rendered');
  if ((await softDeleteSwitch.count()) > 0) {
    const initialSoftDelete = await softDeleteSwitch.evaluate((el) => el.classList.contains('ant-switch-checked'));
    if (!initialSoftDelete) {
      await softDeleteSwitch.click();
      await page.waitForTimeout(200);
    }
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.waitForTimeout(900);
    const softDeleteMenuRow = page.locator('tbody tr', { hasText: '用户管理' }).first();
    await clickRowAction(page, softDeleteMenuRow, '编辑');
    await page.locator('[data-testid="menu-tab-basic"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(300);
    const restoredSoftDeleteSwitch = page.locator('[data-testid="menu-soft-delete-switch"]:visible');
    const restoredSoftDelete =
      (await restoredSoftDeleteSwitch.count()) === 1 &&
      (await restoredSoftDeleteSwitch.evaluate((el) => el.classList.contains('ant-switch-checked')));
    check(restoredSoftDelete === true, 'menu soft delete option saved and restored');
    // 恢复关闭状态并保存，保持页面无弹窗供后续行内排序测试
    await restoredSoftDeleteSwitch.click();
    await page.waitForTimeout(200);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.waitForTimeout(900);
  }
  // 调用编码生成接口验证：新增场景生成编码并递增流水号，编辑场景原样返回现有编码不重新生成
  const codeRuleGenerateResult = await page.evaluate(
    async ({ baseApi }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const treeRes = await fetch(`${baseApi}/api/system/menus/tree?includeButtons=false`, { headers }).then((res) => res.json());
      const findMenu = (nodes) => {
        for (const node of nodes || []) {
          if (node.name === '用户管理') return node;
          const found = findMenu(node.children);
          if (found) return found;
        }
        return null;
      };
      const menu = findMenu(treeRes?.data || []);
      if (!menu) return { ok: false };
      const generate = (body) =>
        fetch(`${baseApi}/api/system/menus/${menu.id}/code-rule/generate`, {
          method: 'POST',
          headers,
          body: JSON.stringify(body),
        }).then((res) => res.json());
      const createRes = await generate({ fieldValues: {}, isEdit: false });
      const editRes = await generate({ fieldValues: {}, isEdit: true, currentCode: createRes?.data?.code || '' });
      return {
        ok: true,
        createCode: createRes?.data?.code || '',
        createGenerated: createRes?.data?.generated,
        editCode: editRes?.data?.code || '',
        editGenerated: editRes?.data?.generated,
      };
    },
    { baseApi: apiUrl },
  );
  check(
    codeRuleGenerateResult.ok && codeRuleGenerateResult.createGenerated === true && codeRuleGenerateResult.createCode.length > 0,
    'menu code rule generates code on create',
  );
  check(
    codeRuleGenerateResult.ok &&
      codeRuleGenerateResult.editGenerated === false &&
      codeRuleGenerateResult.editCode === codeRuleGenerateResult.createCode,
    'menu code rule keeps code unchanged on edit',
  );
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);
  // 行内排序：默认只显示数字，点击后出现输入框；修改排序值并回车保存后恢复数字展示
  const sortRowAnchor = page.locator('tbody tr', { hasText: '用户管理' }).first();
  const sortRowId = await sortRowAnchor.getAttribute('rowid');
  const sortDisplay = page
    .locator(`tbody tr[rowid="${sortRowId}"] [data-testid="menu-sort-display"]`)
    .filter({ visible: true })
    .first();
  check(
    (await sortDisplay.count()) === 1 && (await page.locator('[data-testid="menu-sort-input"]').count()) === 0,
    'menu sort input hidden until clicked',
  );
  await sortDisplay.click();
  const inlineSortInput = page
    .locator(`tbody tr[rowid="${sortRowId}"] [data-testid="menu-sort-input"]`)
    .filter({ visible: true })
    .first();
  await inlineSortInput.waitFor({ state: 'visible', timeout: 3000 });
  check(await inlineSortInput.isVisible(), 'menu sort input appears after click');
  await inlineSortInput.fill('6');
  await inlineSortInput.press('Enter');
  await page.waitForTimeout(900);
  const updatedSortRowAnchor = page.locator('tbody tr', { hasText: '用户管理' }).first();
  const updatedSortRowId = await updatedSortRowAnchor.getAttribute('rowid');
  const updatedSortDisplay = page
    .locator(`tbody tr[rowid="${updatedSortRowId}"] [data-testid="menu-sort-display"]`)
    .filter({ visible: true })
    .first();
  check((await updatedSortDisplay.innerText()) === '6', 'menu inline sort updated');

  await page.locator('.user-trigger').click();
  await page.waitForTimeout(400);
  await page.getByText('修改密码', { exact: true }).click();
  await page.waitForTimeout(400);
  check((await page.locator('.ant-modal input[type="password"]').count()) === 3, 'change password modal opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(300);

  // 主题设置与暗色模式
  await page.goto(`${frontendUrl}/dashboard`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  const lightBg = await page.evaluate(() => getComputedStyle(document.body).backgroundColor);
  await page.locator('[data-testid="theme-settings"]').click();
  await page.waitForTimeout(350);
  check((await page.locator('[data-testid="theme-panel"]').count()) === 1, 'theme settings panel opens');
  await page.locator('[data-testid="theme-dark-switch"]').click();
  await page.waitForTimeout(400);
  const darkMode = await page.evaluate(() => document.documentElement.dataset.theme);
  const darkBg = await page.evaluate(() => getComputedStyle(document.body).backgroundColor);
  check(darkMode === 'dark' && darkBg !== lightBg, 'dark mode toggle applies dark theme', `${lightBg} -> ${darkBg}`);
  // 顶部独立亮暗切换图标已移除；暗色模式同步切换 vxe 暗色变量且侧边栏保持深色
  const darkThemeConsistency = await page.evaluate(() => ({
    headerToggleCount: document.querySelectorAll('[data-testid="theme-toggle"]').length,
    vxeTheme: document.documentElement.getAttribute('data-vxe-ui-theme'),
  }));
  const darkSiderBg = await page.locator('.sider').evaluate((el) => getComputedStyle(el).backgroundColor);
  check(
    darkThemeConsistency.headerToggleCount === 0 &&
      darkThemeConsistency.vxeTheme === 'dark' &&
      darkSiderBg !== 'rgb(255, 255, 255)',
    'dark mode applies dark sidebar and vxe theme',
    `${darkThemeConsistency.headerToggleCount}/${darkThemeConsistency.vxeTheme}/${darkSiderBg}`,
  );
  check(
    (await page.locator('[data-testid^="theme-color-"]').count()) >= 12,
    'theme preset palette expanded',
    String(await page.locator('[data-testid^="theme-color-"]').count()),
  );
  await page.locator('[data-testid="theme-color-52c41a"]').click();
  await page.waitForTimeout(250);
  const primaryColor = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-primary'));
  check(primaryColor === '#52c41a', 'theme color preset applies', primaryColor);
  await page.locator('[data-testid="sidebar-color-1f1f1f"]').click();
  await page.waitForTimeout(250);
  const siderVar = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-sider-bg'));
  const siderBg = await page.locator('.sider').evaluate((el) => getComputedStyle(el).backgroundColor);
  check(
    siderVar === '#1f1f1f' && siderBg === 'rgb(31, 31, 31)',
    'sidebar background color preset applies',
    `${siderVar}/${siderBg}`,
  );
  await page.locator('[data-testid="sidebar-text-color-ffd666"]').click();
  await page.waitForTimeout(250);
  const siderTextVar = await page.evaluate(() =>
    document.documentElement.style.getPropertyValue('--lx-sider-text'),
  );
  const siderTextColor = await page
    .locator('.sider-menu .ant-menu-item')
    .first()
    .evaluate((el) => getComputedStyle(el).color);
  check(
    siderTextVar === '#ffd666' && siderTextColor === 'rgb(255, 214, 102)',
    'sidebar text color preset applies',
    `${siderTextVar}/${siderTextColor}`,
  );
  await page.locator('[data-testid="theme-reset"]').click();
  await page.waitForTimeout(300);
  const resetMode = await page.evaluate(() => document.documentElement.dataset.theme);
  const resetColor = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-primary'));
  const resetSider = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-sider-bg'));
  const resetSiderText = await page.evaluate(() =>
    document.documentElement.style.getPropertyValue('--lx-sider-text'),
  );
  check(
    resetMode === 'light' &&
      resetColor === '#1677ff' &&
      resetSider === '#001529' &&
      resetSiderText === '#d9d9d9',
    'theme reset restores defaults',
    `${resetMode}/${resetColor}/${resetSider}/${resetSiderText}`,
  );
  await page.keyboard.press('Escape');
  await page.waitForTimeout(200);
  await page.locator('.logo').click();
  await page.waitForTimeout(300);

  // 多语言切换
  await page.locator('[data-testid="locale-trigger"]').click();
  await page.waitForTimeout(300);
  await page.getByText('English', { exact: true }).click();
  await page.waitForTimeout(400);
  const enLayoutText = await page.locator('.layout').innerText();
  check(
    enLayoutText.includes('Super Admin') &&
      enLayoutText.includes('Dashboard') &&
      enLayoutText.includes('System'),
    'language switch to English',
  );
  await page.locator('[data-testid="locale-trigger"]').click();
  await page.waitForTimeout(300);
  await page.getByText('简体中文', { exact: true }).click();
  await page.waitForTimeout(400);
  const zhLayoutText = await page.locator('.layout').innerText();
  check(
    zhLayoutText.includes('超级管理员') && zhLayoutText.includes('系统管理'),
    'language switch back to Chinese',
  );

  // 代码生成页面
  await page.goto(`${frontendUrl}/system/codegen`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(700);
  const codegenText = await page.locator('body').innerText();
  check(codegenText.includes('代码生成器') && codegenText.includes('生成配置'), 'codegen page rendered');
  check(
    (await page.locator('[data-testid="codegen-table-list"] tbody tr').count()) > 0,
    'codegen tables loaded',
  );
  // 代码生成页面表清单与字段清单需展示中文业务注释，便于确认表与字段用途
  const codegenTableListText = await page.locator('[data-testid="codegen-table-list"]').innerText();
  check(codegenTableListText.includes('表注释'), 'codegen tables show comment column');
  check(
    (await page.locator('[data-testid="codegen-table-comment"]').count()) === 1 &&
      (await page.locator('[data-testid="codegen-table-comment"]').innerText()).trim().length > 0,
    'codegen selected table comment visible',
  );
  const codegenBodyText = await page.locator('body').innerText();
  check(
    codegenBodyText.includes('字段注释') && codegenBodyText.includes('自增主键'),
    'codegen fields show comments',
  );
  const e2eEntity = `E2eGen${Date.now()}`;
  await page.locator('[data-testid="codegen-entity"]').fill(e2eEntity);
  await page.locator('[data-testid="codegen-module"]').fill('e2e_gen');
  await page.locator('[data-testid="codegen-menu-name"]').fill('E2E 生成');
  await page.locator('[data-testid="codegen-generate"]').click();
  await page.locator('[data-testid="codegen-result"]').waitFor({ state: 'visible', timeout: 10000 });
  check(
    (await page.locator('[data-testid="codegen-menu-sql"]').innerText()).includes('INSERT INTO sys_menu'),
    'codegen UI generate shows menu sql',
  );
  // 生成完成后页面需明确展示真实写入目录与自动创建菜单的结果，便于确认生成链路生效
  const codegenWriteStatus = await page.locator('[data-testid="codegen-write-status"]').innerText();
  check(
    codegenWriteStatus.includes('文件已写入真实项目目录') && codegenWriteStatus.includes('已创建菜单'),
    'codegen UI shows written path and created menu',
  );

  // V3：公告管理、消息中心、实时通知与在线用户
  let adminToken = null;
  let adminId = null;
  const apiHeaders = () => ({ Authorization: `Bearer ${adminToken}` });
  const badgeCount = () =>
    page.evaluate(() => {
      const el = document.querySelector('[data-testid="message-badge"] .ant-badge-count');
      if (!el) {
        return 0;
      }
      const style = window.getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') {
        return 0;
      }
      return Number((el.textContent || '').replace(/\D/g, '')) || 0;
    });
  const waitBadgeGreaterThan = async (previous, timeout = 5000) => {
    try {
      await page.waitForFunction(
        (prev) => {
          const el = document.querySelector('[data-testid="message-badge"] .ant-badge-count');
          if (!el) {
            return false;
          }
          const style = window.getComputedStyle(el);
          if (style.display === 'none' || style.visibility === 'hidden') {
            return false;
          }
          return Number((el.textContent || '').replace(/\D/g, '')) > prev;
        },
        previous,
        { timeout },
      );
      return true;
    } catch {
      return false;
    }
  };
  const waitToast = async (text, timeout = 8000) => {
    try {
      await page.locator('.ant-message').getByText(text, { exact: false }).first().waitFor({
        state: 'visible',
        timeout,
      });
      return true;
    } catch {
      return false;
    }
  };

  try {
    // 使用独立 User-Agent 模拟独立 API 客户端，避免同设备登录去重策略撤销页面 UI 的管理员会话
    const loginResponse = await page.request.post(`${apiUrl}/api/auth/login`, {
      headers: { 'User-Agent': 'LunarXanadu-E2E-API/1.0' },
      data: { account: 'admin', password: 'Admin@123456' },
    });
    const loginBody = await loginResponse.json();
    adminToken = loginBody?.data?.accessToken || null;
    const profileResponse = await page.request.get(`${apiUrl}/api/auth/profile`, { headers: apiHeaders() });
    const profileBody = await profileResponse.json();
    adminId = profileBody?.data?.id || null;
    check(!!adminToken && !!adminId, 'admin api login for realtime tests');
  } catch (error) {
    fail('admin api login for realtime tests', error.message);
  }

  // 公告管理页面：新增并发布公告
  await page.goto(`${frontendUrl}/system/notice`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(600);
  check(
    (await page.locator('[data-testid="notice-create"]').count()) === 1 &&
      (await page.locator('tbody tr').count()) >= 0,
    'notice page rendered',
  );
  const uiNoticeTitle = `E2E UI Notice ${Date.now()}`;
  try {
    await page.locator('[data-testid="notice-create"]').click();
    await page.locator('[data-testid="notice-title"]').fill(uiNoticeTitle);
    await page.locator('[data-testid="notice-content"]').fill('Created from E2E UI');
    await page.locator('.ant-modal-footer .ant-btn-primary').click();
    const createdRow = page.locator('tbody tr', { hasText: uiNoticeTitle }).first();
    await createdRow.waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'notice created via UI');
    await clickRowAction(page, createdRow, /发\s*布/);
    await page.waitForTimeout(900);
    const publishedText = await page.locator('tbody tr', { hasText: uiNoticeTitle }).first().innerText();
    check(publishedText.includes('已发布'), 'notice published via UI');
  } catch (error) {
    fail('notice UI create and publish', error.message);
  }

  // 实时通知：API 发布公告与发送定向消息
  if (adminToken && adminId) {
    await page.goto(`${frontendUrl}/dashboard`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    const beforeNotice = await badgeCount();
    const rtNoticeTitle = `E2E RT Notice ${Date.now()}`;
    try {
      const createResp = await page.request.post(`${apiUrl}/api/system/notices`, {
        headers: apiHeaders(),
        data: { title: rtNoticeTitle, type: 2, content: 'Realtime notice content', isPinned: false },
      });
      const createBody = await createResp.json();
      const rtNoticeId = createBody?.data;
      check(!!rtNoticeId, 'realtime notice created via api');
      if (rtNoticeId) {
        await page.request.post(`${apiUrl}/api/system/notices/${rtNoticeId}/publish`, {
          headers: apiHeaders(),
        });
        check(await waitToast(`新公告：${rtNoticeTitle}`), 'realtime notice event delivered');
        const incremented = await waitBadgeGreaterThan(beforeNotice);
        check(incremented && (await badgeCount()) > beforeNotice, 'unread badge increments after notice event');
      }
    } catch (error) {
      fail('realtime notice delivery', error.message);
    }

    const beforeMessage = await badgeCount();
    const rtMessageTitle = `E2E RT Message ${Date.now()}`;
    try {
      await page.request.post(`${apiUrl}/api/system/messages/send`, {
        headers: apiHeaders(),
        data: {
          receiverIds: [adminId],
          title: rtMessageTitle,
          content: 'Realtime direct message',
          type: 1,
        },
      });
      check(await waitToast(`新消息：${rtMessageTitle}`), 'realtime message event delivered');
      const incremented = await waitBadgeGreaterThan(beforeMessage);
      check(incremented && (await badgeCount()) > beforeMessage, 'unread badge increments after message event');
    } catch (error) {
      fail('realtime message delivery', error.message);
    }

    // 顶栏消息抽屉与消息中心页面
    try {
      await page.locator('[data-testid="message-bell"]').click();
      await page.locator('[data-testid="message-drawer"]').waitFor({ state: 'visible', timeout: 5000 });
      await page.waitForTimeout(600);
      const drawerText = await page.locator('[data-testid="message-drawer"]').innerText();
      check(drawerText.includes(rtMessageTitle), 'message drawer shows realtime message');
      await page.locator('[data-testid="drawer-read-all"]').click();
      await page.waitForTimeout(600);
      check((await badgeCount()) === 0, 'read all in drawer clears unread badge');
      await page.locator('[data-testid="drawer-view-all"]').click();
      await page.waitForURL('**/message', { timeout: 5000 });
      await page.waitForTimeout(600);
      const messagePageText = await page.locator('body').innerText();
      check(messagePageText.includes(rtMessageTitle), 'message center shows realtime message');
      // 历史消息重新发送：点击按钮 -> 弹出二次确认 -> 确认后提示成功
      const resendRow = page.locator('tbody tr', { hasText: rtMessageTitle }).first();
      await resendRow.waitFor({ state: 'visible', timeout: 5000 });
      const resendRowid = await resendRow.getAttribute('rowid');
      const resendButtonScope = resendRowid ? page.locator(`tbody tr[rowid="${resendRowid}"]`) : resendRow;
      // 固定列克隆导致同一行按钮出现两份，仅统计可见按钮确保页面真实可操作
      const resendButton = resendButtonScope.locator('[data-testid="message-resend"]').filter({ visible: true });
      check((await resendButton.count()) === 1, 'message center resend button visible');
      await resendButton.click();
      await page.locator('.ant-modal-confirm').waitFor({ state: 'visible', timeout: 5000 });
      const resendConfirmText = await page.locator('.ant-modal-confirm').innerText();
      check(
        resendConfirmText.includes('确认重新发送消息') && resendConfirmText.includes(rtMessageTitle),
        'message resend confirm dialog shown',
        resendConfirmText.slice(0, 80),
      );
      await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-primary').click();
      check(await waitToast('重新发送成功'), 'message resend confirmed');
      await page.waitForTimeout(600);
    } catch (error) {
      fail('message drawer and center', error.message);
    }
  }

  // 在线用户与强制下线（独立浏览器上下文模拟被下线会话）
  await page.goto(`${frontendUrl}/monitor/online`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(600);
  check(
    (await page.locator('tbody tr').count()) > 0 &&
      (await page.locator('th').allInnerTexts()).some((text) => text.includes('会话过期')),
    'online page rendered',
  );
  check(
    (await page.locator('[data-testid="online-status-filter"]').count()) === 1,
    'online status filter rendered',
  );
  await page.locator('[data-testid="online-status-filter"]').click();
  await page.waitForTimeout(300);
  const onlineFilterText = await page.locator('.ant-select-dropdown:visible').innerText();
  check(
    onlineFilterText.includes('当前在线') && onlineFilterText.includes('离线') && onlineFilterText.includes('全部'),
    'online status filter uses dictionary options',
    onlineFilterText.replace(/\s+/g, ' '),
  );
  await page.keyboard.press('Escape');
  await page.waitForTimeout(300);

  // 被下线会话使用独立 User-Agent，避免同设备重新登录去重策略影响主浏览器会话
  const victimContext = await browser.newContext({ userAgent: 'LunarXanadu-E2E-Victim/1.0' });
  try {
    const victimPage = await victimContext.newPage();
    const victimErrors = [];
    victimPage.on('pageerror', (error) => victimErrors.push(`pageerror: ${error.message}`));
    victimPage.on('console', (msg) => {
      if (msg.type() === 'error') {
        victimErrors.push(`console: ${msg.text()}`);
      }
    });
    await victimPage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
    await victimPage.locator('input').nth(0).fill('admin');
    await victimPage.locator('input[type="password"]').fill('Admin@123456');
    await victimPage.locator('form button[type="submit"]').first().click();
    try {
      await victimPage.waitForURL('**/dashboard', { timeout: 15000 });
    } catch (navError) {
      const bodyText = await victimPage.locator('body').innerText().catch(() => '');
      throw new Error(
        `${navError.message} | url=${victimPage.url()} | body=${bodyText.slice(0, 300).replace(/\s+/g, ' ')} | errors=${victimErrors.slice(0, 3).join(';')}`,
      );
    }
    await victimPage.waitForTimeout(1200);
    const firstVictimToken = await victimPage.evaluate(() => localStorage.getItem('lunarxanadu_access_token'));
    const victimPayload = JSON.parse(
      Buffer.from(
        String(firstVictimToken).split('.')[1].replace(/-/g, '+').replace(/_/g, '/'),
        'base64',
      ).toString('utf8'),
    );
    const firstVictimSid = victimPayload.sid;
    check(!!firstVictimSid, 'victim session id parsed');

    // 同一设备再次登录：后端应撤销该设备旧会话并仅保留最新会话，旧访问令牌立即失效
    const reloginData = await victimPage.evaluate(async ({ baseApi }) => {
      const res = await fetch(`${baseApi}/api/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ account: 'admin', password: 'Admin@123456' }),
      }).then((r) => r.json());
      return res?.data || null;
    }, { baseApi: apiUrl });
    check(!!reloginData?.accessToken, 'same device relogin succeeds');
    const oldVictimTokenResp = await page.request.get(`${apiUrl}/api/auth/profile`, {
      headers: { Authorization: `Bearer ${firstVictimToken}` },
    });
    check(oldVictimTokenResp.status() === 401, 'relogin revokes previous same-device session');
    await victimPage.evaluate((loginData) => {
      localStorage.setItem('lunarxanadu_access_token', loginData.accessToken);
      localStorage.setItem('lunarxanadu_refresh_token', loginData.refreshToken);
    }, reloginData);
    const victimToken = reloginData.accessToken;
    const victimSid = JSON.parse(
      Buffer.from(
        String(victimToken).split('.')[1].replace(/-/g, '+').replace(/_/g, '/'),
        'base64',
      ).toString('utf8'),
    ).sid;
    await victimPage.reload({ waitUntil: 'networkidle' });
    await victimPage.waitForTimeout(1200);

    await page.reload({ waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    // vxe-table 不支持在 tr 上直接输出任意 data 属性，在线会话行改用 online-session-会话ID 样式类定位
    const victimRows = page.locator(`tr[class*="online-session-${victimSid}"]`);
    await victimRows.first().waitFor({ state: 'visible', timeout: 8000 });
    check((await victimRows.count()) > 0, 'victim session visible in online list');
    // 等新会话行渲染后再断言同设备 UA 在列表中只保留当前一条“当前在线”记录；
    // vxe-grid 固定列会渲染主表与固定列两份 tr 副本，因此按唯一 online-session-会话ID 样式类去重统计
    const sameDeviceSessionClasses = await page
      .locator('tbody tr', { hasText: 'LunarXanadu-E2E-Victim/1.0' })
      .evaluateAll((rows) => [
        ...new Set(
          rows.flatMap((row) =>
            [...row.classList].filter((name) => name.startsWith('online-session-')),
          ),
        ),
      ]);
    check(
      sameDeviceSessionClasses.length === 1 && sameDeviceSessionClasses[0].includes(victimSid),
      'same device relogin keeps single online session',
      `sessions=${sameDeviceSessionClasses.join(',')}`,
    );
    await clickRowAction(page, victimRows.first(), /强制下线/);
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
    await victimPage.waitForURL('**/login**', { timeout: 8000 });
    const victimTokens = await victimPage.evaluate(() => ({
      access: localStorage.getItem('lunarxanadu_access_token'),
      refresh: localStorage.getItem('lunarxanadu_refresh_token'),
    }));
    check(
      victimPage.url().includes('/login') && !victimTokens.access && !victimTokens.refresh,
      'force logout redirects victim to login and clears tokens',
    );
    const oldTokenResp = await page.request.get(`${apiUrl}/api/auth/profile`, {
      headers: { Authorization: `Bearer ${victimToken}` },
    });
    check(oldTokenResp.status() === 401, 'force logged out token rejected', `status=${oldTokenResp.status()}`);
    check(victimErrors.length === 0, 'victim page has no console errors', JSON.stringify(victimErrors.slice(0, 5)));
  } catch (error) {
    fail('online force logout scenario', error.message);
  } finally {
    await victimContext.close();
  }

  // 在线用户 IP 拉黑/取消拉黑：使用自定义 X-Forwarded-For 与 User-Agent 创建独立来源会话，
  // 在在线用户页拉黑该 IP 后验证已有令牌失效与登录被拒，再通过 IP 黑名单弹窗取消拉黑并恢复登录。
  const blacklistIp = '198.51.100.88';
  const blacklistContext = await browser.newContext({
    userAgent: 'LunarXanadu-E2E-Blacklist/1.0',
    extraHTTPHeaders: { 'X-Forwarded-For': blacklistIp },
  });
  try {
    const blockedLoginSetup = await blacklistContext.request.post(`${apiUrl}/api/auth/login`, {
      data: { account: 'admin', password: 'Admin@123456' },
    });
    const blockedLoginData = await blockedLoginSetup.json();
    const blacklistVictimToken = blockedLoginData?.data?.accessToken || '';
    check(!!blacklistVictimToken, 'blacklist scenario session created');
    await page.goto(`${frontendUrl}/monitor/online`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const blacklistRow = page.locator('tbody tr', { hasText: blacklistIp }).first();
    await blacklistRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, blacklistRow, '[data-testid="online-blacklist-btn"]');
    await page.locator('.ant-modal:visible [data-testid="online-blacklist-reason"]').fill('E2E 异常登录');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('拉黑成功'), 'blacklist ip via online page UI');
    const blockedProfileResp = await page.request.get(`${apiUrl}/api/auth/profile`, {
      headers: { Authorization: `Bearer ${blacklistVictimToken}` },
    });
    check(blockedProfileResp.status() === 401, 'blacklist ip revokes existing session', `status=${blockedProfileResp.status()}`);
    const blockedLoginResp = await page.request.post(`${apiUrl}/api/auth/login`, {
      headers: { 'X-Forwarded-For': blacklistIp },
      data: { account: 'admin', password: 'Admin@123456' },
    });
    const blockedLoginBody = await blockedLoginResp.json();
    check(
      blockedLoginResp.status() === 403 && String(blockedLoginBody?.message || '').includes('禁止登录'),
      'blacklisted ip login blocked',
      `status=${blockedLoginResp.status()} body=${JSON.stringify(blockedLoginBody).slice(0, 120)}`,
    );
    await page.locator('[data-testid="online-blacklist-list-btn"]').click();
    await page.locator('.ant-modal:visible [data-testid="online-blacklist-table"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    check(
      (await page.locator('.ant-modal:visible [data-testid="online-blacklist-table"]').innerText()).includes(blacklistIp),
      'blacklist management lists blocked ip',
    );
    await page.locator('.ant-modal:visible [data-testid="online-blacklist-remove"]').first().click();
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
    check(await waitToast('已取消拉黑'), 'unblacklist ip via blacklist modal UI');
    await page.waitForTimeout(600);
    check(
      !(await page.locator('.ant-modal:visible [data-testid="online-blacklist-table"]').innerText()).includes(blacklistIp),
      'blacklist management removes unblocked ip',
    );
    const unblockedLoginResp = await page.request.post(`${apiUrl}/api/auth/login`, {
      headers: { 'X-Forwarded-For': blacklistIp },
      data: { account: 'admin', password: 'Admin@123456' },
    });
    const unblockedLoginBody = await unblockedLoginResp.json();
    check(
      unblockedLoginResp.status() === 200 && !!unblockedLoginBody?.data?.accessToken,
      'ip login restored after unblacklist',
      `status=${unblockedLoginResp.status()}`,
    );
    await page.keyboard.press('Escape');
    await page.waitForTimeout(300);
  } catch (error) {
    fail('online blacklist scenario', error.message);
  } finally {
    await blacklistContext.close();
  }

  // V4：小工具、服务监控、敏感词、定时任务与后台任务页面
  try {
    await page.goto(`${frontendUrl}/tools`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(500);
    // 小工具已改为标签页模式：每个标签页只展示一个工具，测试需先切换到对应标签页
    const switchToolTab = async (tabKey) => {
      await page.locator(`[data-testid="tool-tab-${tabKey}"]`).click();
      await page.waitForTimeout(250);
    };
    await page.locator('[data-testid="tool-base64-input"]').fill('hello');
    await page.locator('[data-testid="tool-base64-encode"]').click();
    await page.waitForTimeout(500);
    const encoded = await page.locator('[data-testid="tool-base64-output"]').inputValue();
    check(encoded === 'aGVsbG8=', 'tools base64 encode via UI', encoded);
    await page.locator('[data-testid="tool-base64-input"]').fill('aGVsbG8=');
    await page.locator('[data-testid="tool-base64-decode"]').click();
    await page.waitForTimeout(500);
    const decoded = await page.locator('[data-testid="tool-base64-output"]').inputValue();
    check(decoded === 'hello', 'tools base64 decode via UI', decoded);
    await switchToolTab('sm3');
    await page.locator('[data-testid="tool-sm3-input"]').fill('abc');
    await page.locator('[data-testid="tool-sm3-btn"]').click();
    await page.waitForTimeout(500);
    const sm3 = await page.locator('[data-testid="tool-sm3-output"]').inputValue();
    check(sm3 === '66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0', 'tools sm3 via UI', sm3);
    await switchToolTab('sm4');
    await page.locator('[data-testid="tool-sm4-input"]').fill('LunarXanadu SM4 UI');
    await page.locator('[data-testid="tool-sm4-encrypt"]').click();
    await page.waitForTimeout(500);
    const sm4Cipher = await page.locator('[data-testid="tool-sm4-output"]').inputValue();
    check(sm4Cipher.length > 0 && sm4Cipher.length % 32 === 0, 'tools sm4 encrypt via UI', sm4Cipher);
    await page.locator('[data-testid="tool-sm4-input"]').fill(sm4Cipher);
    await page.locator('[data-testid="tool-sm4-decrypt"]').click();
    await page.waitForTimeout(500);
    const sm4Plain = await page.locator('[data-testid="tool-sm4-output"]').inputValue();
    check(sm4Plain === 'LunarXanadu SM4 UI', 'tools sm4 decrypt via UI', sm4Plain);
    await switchToolTab('sm2');
    await page.locator('[data-testid="tool-sm2-keypair"]').click();
    await page.waitForTimeout(600);
    const sm2KeyLen = (await page.locator('[data-testid="tool-sm2-private"]').inputValue()).length;
    check(sm2KeyLen === 64, 'tools sm2 keypair via UI', String(sm2KeyLen));
    await page.locator('[data-testid="tool-sm2-input"]').fill('LunarXanadu SM2 UI');
    await page.locator('[data-testid="tool-sm2-sign"]').click();
    await page.waitForTimeout(600);
    const sm2SigLen = (await page.locator('[data-testid="tool-sm2-signature"]').inputValue()).length;
    check(sm2SigLen === 128, 'tools sm2 sign via UI', String(sm2SigLen));
    await page.locator('[data-testid="tool-sm2-verify"]').click();
    await page.waitForTimeout(600);
    const sm2VerifyResult = await page.locator('[data-testid="tool-sm2-output"]').inputValue();
    check(sm2VerifyResult === '验签通过', 'tools sm2 verify via UI', sm2VerifyResult);
    await page.locator('[data-testid="tool-sm2-encrypt"]').click();
    await page.waitForTimeout(700);
    const sm2CipherLen = (await page.locator('[data-testid="tool-sm2-cipher"]').inputValue()).length;
    check(sm2CipherLen >= 128, 'tools sm2 encrypt via UI', String(sm2CipherLen));
    await page.locator('[data-testid="tool-sm2-decrypt"]').click();
    await page.waitForTimeout(700);
    const sm2Plain = await page.locator('[data-testid="tool-sm2-output"]').inputValue();
    check(sm2Plain === 'LunarXanadu SM2 UI', 'tools sm2 decrypt via UI', sm2Plain);
    await switchToolTab('qr');
    await page.locator('[data-testid="tool-qr-input"]').fill('https://example.com/e2e');
    await page.locator('[data-testid="tool-qr-btn"]').click();
    await page.locator('[data-testid="tool-qr-output"] svg').waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="tool-qr-output"] svg').count()) === 1, 'tools qrcode generated via UI');
    await switchToolTab('apijson');
    await page.locator('[data-testid="apijson-builder"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="apijson-preview"]').waitFor({ state: 'visible', timeout: 8000 });
    const apiJsonPreview = await page.locator('[data-testid="apijson-preview"]').innerText();
    check(
      apiJsonPreview.includes('sys_notice') &&
        (await page.locator('[data-testid="tool-apijson-input"]').count()) === 0,
      'tools apijson builder replaces raw json input',
      apiJsonPreview.slice(0, 80),
    );
    // 将每页条数改为 3，验证结构化表单可直接生成查询条件并查询
    const apiJsonCountInput = page
      .locator('[data-testid="apijson-count"] input, input[data-testid="apijson-count"]')
      .first();
    await apiJsonCountInput.fill('3');
    await apiJsonCountInput.blur();
    await page.locator('[data-testid="tool-apijson-btn"]').click();
    await page.waitForTimeout(700);
    const apiJsonOutput = await page.locator('[data-testid="tool-apijson-output"]').innerText();
    check(apiJsonOutput.includes('"[]"'), 'tools apijson query via UI', apiJsonOutput.slice(0, 80));
  } catch (error) {
    fail('tools UI scenario', error.message);
  }

  try {
    await page.goto(`${frontendUrl}/monitor/server`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const monitorText = await page.locator('[data-testid="server-monitor"]').innerText();
    check(
      monitorText.includes('CPU 使用率') &&
        monitorText.includes('工作集内存') &&
        monitorText.includes('磁盘信息') &&
        monitorText.includes('主机名'),
      'server monitor rendered',
    );
  } catch (error) {
    fail('server monitor UI scenario', error.message);
  }

  const e2eSensitiveWord = `E2E敏感词${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/sensitive`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="sensitive-create"]').click();
    await page.locator('[data-testid="sensitive-word"]').fill(e2eSensitiveWord);
    await page.locator('.ant-modal-footer .ant-btn-primary').click();
    await page.locator('tbody tr', { hasText: e2eSensitiveWord }).first().waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'sensitive word created via UI');
    await page.locator('[data-testid="sensitive-check-text"]').fill(`这是一段包含${e2eSensitiveWord}的文本`);
    await page.locator('[data-testid="sensitive-check-btn"]').click();
    await page.locator('[data-testid="sensitive-check-result"]').waitFor({ state: 'visible', timeout: 5000 });
    const checkText = await page.locator('[data-testid="sensitive-check-result"]').innerText();
    check(checkText.includes('命中敏感词') && checkText.includes(e2eSensitiveWord), 'sensitive word check via UI');
  } catch (error) {
    fail('sensitive UI scenario', error.message);
  }

  const e2eJobName = `E2E Job ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/job`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="job-create"]').click();
    await page.locator('[data-testid="job-name"]').fill(e2eJobName);
    await page.locator('[data-testid="job-cron"]').fill('0 0 1 * *');
    await page.locator('.ant-modal-footer .ant-btn-primary').click();
    const jobRow = page.locator('tbody tr', { hasText: e2eJobName }).first();
    await jobRow.waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'job created via UI');
    await clickRowAction(page, jobRow, /立即执行/);
    check(await waitToast('执行成功'), 'job run immediately via UI');
    await page.waitForTimeout(800);
    await clickRowAction(page, page.locator('tbody tr', { hasText: e2eJobName }).first(), '日志');
    const jobLogModal = page.locator('.ant-modal:visible', { hasText: '任务日志' }).last();
    await jobLogModal.waitFor({ state: 'visible', timeout: 6000 });
    await jobLogModal.getByText('noop executed').first().waitFor({ state: 'visible', timeout: 6000 }).catch(() => {});
    const jobLogText = await jobLogModal.innerText();
    check(jobLogText.includes('noop executed'), 'job log shown via UI', jobLogText.slice(0, 200));
  } catch (error) {
    fail('job UI scenario', error.message);
  }

  // 配置化处理器：动态字段表单渲染与 HTTP 请求任务执行
  const e2eHttpJobName = `E2E HTTP Job ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/job`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="job-create"]').click();
    await page.locator('[data-testid="job-name"]').fill(e2eHttpJobName);
    await page.locator('[data-testid="job-cron"]').fill('0 0 1 * *');
    await page.locator('[data-testid="job-handler"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: 'http-request -' })
      .first()
      .click();
    await page.locator('[data-testid="job-field-url"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="job-field-url"]').count()) === 1 &&
        (await page.locator('[data-testid="job-field-sql"]').count()) === 0,
      'job handler schema renders dynamic form',
    );
    await page.locator('[data-testid="job-field-url"]').fill(`${apiUrl}/api/auth/captcha`);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    const httpJobRow = page.locator('tbody tr', { hasText: e2eHttpJobName }).first();
    await httpJobRow.waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'configured http job created via UI');
    await clickRowAction(page, httpJobRow, /立即执行/);
    check(await waitToast('执行成功'), 'configured http job run via UI');
    await page.waitForTimeout(800);
    await clickRowAction(page, page.locator('tbody tr', { hasText: e2eHttpJobName }).first(), '日志');
    const httpLogModal = page.locator('.ant-modal:visible', { hasText: '任务日志' }).last();
    await httpLogModal.waitFor({ state: 'visible', timeout: 6000 });
    await page.waitForTimeout(500);
    const httpLogText = await httpLogModal.innerText();
    check(httpLogText.includes('HTTP 200'), 'configured http job log shows response', httpLogText.slice(0, 200));
  } catch (error) {
    fail('configured job handler UI scenario', error.message);
  }

  // 固定间隔（秒）调度：页面切换调度方式并创建秒级任务
  const e2eIntervalJobName = `E2E Interval Job ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/job`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="job-create"]').click();
    await page.locator('[data-testid="job-name"]').fill(e2eIntervalJobName);
    await page
      .locator('.ant-modal:visible .ant-radio-button-wrapper')
      .filter({ hasText: '固定间隔' })
      .first()
      .click();
    const intervalInput = page
      .locator('[data-testid="job-interval-seconds"] input, input[data-testid="job-interval-seconds"]')
      .first();
    await intervalInput.waitFor({ state: 'visible', timeout: 5000 });
    await intervalInput.fill('5');
    check(
      (await page.locator('[data-testid="job-cron"]').count()) === 0,
      'interval schedule hides cron input',
    );
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').last().click();
    const intervalRow = page.locator('tbody tr', { hasText: e2eIntervalJobName }).first();
    await intervalRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await intervalRow.innerText()).includes('每 5 秒'), 'interval job row shows seconds plan');
  } catch (error) {
    fail('interval job UI scenario', error.message);
  }

  // 自定义任务处理器：页面配置基础执行器 SQL、字段与模板，并在新建定时任务时选择执行
  const e2eCustomCode = `e2e-custom-${Date.now()}`;
  const e2eCustomJobName = `E2E Custom Job ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/job`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="job-handler-manage"]').click();
    await page.locator('[data-testid="custom-handler-create"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="custom-handler-create"]').click();
    await page.locator('[data-testid="custom-handler-code"]').fill(e2eCustomCode);
    await page.locator('[data-testid="custom-handler-name"]').fill('E2E 自定义处理器');
    await page.locator('[data-testid="custom-handler-base"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: 'sql -' })
      .first()
      .click();
    // 参数模板改为按基础执行器字段生成的结构化表单，不再手写 JSON 文本
    await page.locator('[data-testid="custom-template-field-sql"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="custom-handler-template"]').count()) === 0 &&
        (await page.locator('[data-testid="custom-template-field-sql"]').count()) === 1,
      'custom handler template uses structured form',
    );
    await page.locator('[data-testid="custom-template-field-sql"]').fill('SELECT {{value}} AS custom_value');
    await page.locator('[data-testid="custom-handler-add-field"]').click();
    await page.locator('[data-testid="custom-handler-field-key-0"]').fill('value');
    await page.locator('[data-testid="custom-handler-field-label-0"]').fill('查询值');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').last().click();
    check(await waitToast('创建成功'), 'custom handler created via UI');
    await page.waitForTimeout(500);
    // 关闭处理器管理弹窗，继续验证新建任务时可直接选择自定义处理器并动态渲染字段表单
    await page.locator('.ant-modal:visible .ant-modal-close').first().click();
    await page.waitForTimeout(500);
    await page.locator('[data-testid="job-create"]').click();
    await page.locator('[data-testid="job-name"]').fill(e2eCustomJobName);
    await page.locator('[data-testid="job-cron"]').fill('0 0 1 * *');
    await page.locator('[data-testid="job-handler"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: e2eCustomCode })
      .first()
      .click();
    await page.locator('[data-testid="job-field-value"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="job-field-value"]').count()) === 1,
      'custom job handler schema renders dynamic form',
    );
    await page.locator('[data-testid="job-field-value"]').fill('9');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').last().click();
    const customJobRow = page.locator('tbody tr', { hasText: e2eCustomJobName }).first();
    await customJobRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, customJobRow, /立即执行/);
    check(await waitToast('执行成功'), 'custom job run via UI');
    await page.waitForTimeout(800);
    await clickRowAction(page, page.locator('tbody tr', { hasText: e2eCustomJobName }).first(), '日志');
    const customLogModal = page.locator('.ant-modal:visible', { hasText: '任务日志' }).last();
    await customLogModal.waitFor({ state: 'visible', timeout: 6000 });
    await page.waitForTimeout(500);
    const customLogText = await customLogModal.innerText();
    check(
      customLogText.includes('custom_value') && customLogText.includes('9'),
      'custom job log shows rendered sql result',
      customLogText.slice(0, 200),
    );
  } catch (error) {
    fail('custom job handler UI scenario', error.message);
  }

  const e2eTaskPayload = `e2e-task-${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/monitor/task`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="task-create"]').click();
    await page.locator('[data-testid="task-payload"]').fill(e2eTaskPayload);
    await page.locator('.ant-modal-footer .ant-btn-primary').click();
    const taskRow = page.locator('tbody tr', { hasText: e2eTaskPayload }).first();
    await taskRow.waitFor({ state: 'visible', timeout: 8000 });
    try {
      await page.waitForFunction(
        (payload) =>
          Array.from(document.querySelectorAll('tbody tr')).some(
            (tr) => (tr.textContent || '').includes(payload) && (tr.textContent || '').includes('成功'),
          ),
        e2eTaskPayload,
        { timeout: 10000 },
      );
      check(true, 'background task completed via UI');
    } catch {
      check(false, 'background task completed via UI', await taskRow.innerText().catch(() => ''));
    }
  } catch (error) {
    fail('background task UI scenario', error.message);
  }

  // 配置化后台任务：SQL 处理器动态字段表单渲染并执行只读查询
  try {
    await page.goto(`${frontendUrl}/monitor/task`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="task-create"]').click();
    await page.locator('[data-testid="task-type"]').click();
    // 处理器数量随自定义处理器增长，使用下拉搜索过滤确保目标项进入虚拟列表可见区域
    await page.keyboard.type('sql');
    await page.waitForTimeout(300);
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: 'sql -' })
      .first()
      .click();
    await page.locator('[data-testid="task-field-sql"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="task-field-sql"]').count()) === 1 &&
        (await page.locator('[data-testid="task-payload"]').count()) === 0,
      'task handler schema renders dynamic form',
    );
    await page.locator('[data-testid="task-field-sql"]').fill('SELECT 7 AS e2e_value');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.locator('tbody tr', { hasText: 'e2e_value' }).first().waitFor({ state: 'visible', timeout: 8000 });
    try {
      await page.waitForFunction(
        () =>
          Array.from(document.querySelectorAll('tbody tr')).some(
            (tr) => (tr.textContent || '').includes('e2e_value') && (tr.textContent || '').includes('成功'),
          ),
        null,
        { timeout: 10000 },
      );
      check(true, 'configured sql background task completed via UI');
    } catch {
      check(
        false,
        'configured sql background task completed via UI',
        await page.locator('tbody tr', { hasText: 'e2e_value' }).first().innerText().catch(() => ''),
      );
    }
  } catch (error) {
    fail('configured task handler UI scenario', error.message);
  }

  // V5：邮件发送、事件日志、日志归档与页面水印
  const e2eEmailSubject = `E2E Email ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/email`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="email-to"]').fill('e2e@example.com');
    await page.locator('[data-testid="email-subject"]').fill(e2eEmailSubject);
    await page.locator('[data-testid="email-body"]').fill('email body from e2e');
    await page.locator('[data-testid="email-send"]').click();
    check(await waitToast('发送成功'), 'email sent via UI');
    const emailRow = page.locator('tbody tr', { hasText: e2eEmailSubject }).first();
    await emailRow.waitFor({ state: 'visible', timeout: 8000 });
    const emailRowText = await emailRow.innerText();
    check(emailRowText.includes('成功') && emailRowText.includes('Log'), 'email log visible via UI');
  } catch (error) {
    fail('email UI scenario', error.message);
  }

  try {
    await page.goto(`${frontendUrl}/monitor/event`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const eventText = await page.locator('[data-testid="event-page"]').innerText();
    check(eventText.includes('EmailSentEvent') && eventText.includes('LoginSucceededEvent'), 'domain event log page rendered');
  } catch (error) {
    fail('domain events UI scenario', error.message);
  }

  try {
    await page.goto(`${frontendUrl}/log/archive`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="archive-create"]').click();
    check(await waitToast('归档成功'), 'log archive created via UI');
    const archiveRow = page.locator('tbody tr', { hasText: '.json' }).first();
    await archiveRow.waitFor({ state: 'visible', timeout: 8000 });
    const archiveText = await page.locator('[data-testid="archive-page"]').innerText();
    check(archiveText.includes('登录日志') && archiveText.includes('下载'), 'log archive list rendered via UI');
  } catch (error) {
    fail('log archive UI scenario', error.message);
  }

  if (adminToken) {
    try {
      const brandResp = await page.request.get(`${apiUrl}/api/system/branding`, { headers: apiHeaders() });
      const brandBody = await brandResp.json();
      const branding = brandBody?.data;
      check(!!branding, 'branding config found for UI test');
      if (branding) {
        const brandPayload = {
          brandName: branding.brandName,
          brandSubtitle: branding.brandSubtitle || '',
          logoUrl: branding.logoUrl || '',
          logoMark: branding.logoMark || 'L',
          watermarkEnabled: true,
          watermarkText: branding.watermarkText || branding.brandName,
        };
        await page.request.put(`${apiUrl}/api/system/branding`, {
          headers: apiHeaders(),
          data: brandPayload,
        });
        await page.goto(`${frontendUrl}/dashboard`, { waitUntil: 'networkidle' });
        await page.waitForTimeout(700);
        check((await page.locator('[data-testid="watermark-layer"]').count()) === 1, 'page watermark visible when enabled');
        await page.request.put(`${apiUrl}/api/system/branding`, {
          headers: apiHeaders(),
          data: { ...brandPayload, watermarkEnabled: false },
        });
        await page.reload({ waitUntil: 'networkidle' });
        await page.waitForTimeout(500);
        check((await page.locator('[data-testid="watermark-layer"]').count()) === 0, 'page watermark hidden when disabled');
      }
    } catch (error) {
      fail('page watermark UI scenario', error.message);
    }
  }

  // 租户品牌配置 UI：每个租户唯一一条品牌记录，保存后左上角 Logo 与品牌名称即时更新
  try {
    await page.goto(`${frontendUrl}/system/config`, { waitUntil: 'networkidle' });
    await page.locator('[data-testid="branding-name"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(400);
    const initialBrand = await page.locator('[data-testid="branding-name"]').inputValue();
    check(
      initialBrand === 'LunarXanadu' && (await page.locator('[data-testid="branding-preview"]').count()) === 1,
      'tenant branding card rendered with single record',
    );
    await page.locator('[data-testid="branding-name"]').fill('E2E 品牌名称');
    await page.locator('[data-testid="branding-mark"]').fill('E');
    await page.locator('[data-testid="branding-save"]').click();
    check(await waitToast('保存成功'), 'tenant branding saved via UI');
    await page.waitForTimeout(400);
    const layoutBrand = await page.locator('[data-testid="layout-brand"]').innerText();
    check(
      layoutBrand.includes('E2E 品牌名称') && layoutBrand.includes('E'),
      'layout brand updates immediately after save',
      layoutBrand,
    );
    const restoreBrand = await page.request.put(`${apiUrl}/api/system/branding`, {
      headers: apiHeaders(),
      data: {
        brandName: 'LunarXanadu',
        brandSubtitle: '',
        logoUrl: '',
        logoMark: 'L',
        watermarkEnabled: false,
        watermarkText: 'LunarXanadu',
      },
    });
    check(restoreBrand.ok(), 'tenant branding restored after UI test');
  } catch (error) {
    fail('tenant branding UI scenario', error.message);
  }

  // V6：邮件模板与 IP 归属地页面
  const e2eTemplateCode = `e2e_tpl_${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/system/email-template`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="template-create"]').click();
    await page.locator('[data-testid="template-code"]').fill(e2eTemplateCode);
    await page.locator('[data-testid="template-name"]').fill('E2E 模板');
    await page.locator('[data-testid="template-subject"]').fill('欢迎 {{name}}');
    await page.locator('[data-testid="template-body"]').fill('你好 {{name}}，这是 E2E 模板邮件');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    const templateRow = page.locator('tbody tr', { hasText: e2eTemplateCode }).first();
    await templateRow.waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'email template created via UI');
    await clickRowAction(page, templateRow, /发送测试/);
    const sendModal = page.locator('.ant-modal:visible', { hasText: '发送测试邮件' }).last();
    await sendModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="template-send-to"]').fill('e2e@example.com');
    // 发送测试变量由模板占位符自动生成变量行，直接修改示例值即可，无需手写 JSON
    await page.locator('[data-testid="template-variables"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="template-variables-key-0"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="template-variables-key-0"]').inputValue()) === 'name',
      'email template variables auto generated from placeholders',
    );
    await page.locator('[data-testid="template-variables-value-0"]').fill('E2E');
    await sendModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('发送成功'), 'email template test send via UI');
  } catch (error) {
    fail('email template UI scenario', error.message);
  }

  const e2eIpHint = `198.51.100.${Math.floor(Math.random() * 200) + 1}`;
  try {
    await page.goto(`${frontendUrl}/system/ip-location`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="ip-location-create"]').click();
    await page.locator('[data-testid="ip-location-cidr"]').fill('198.51.100.0/24');
    await page.locator('[data-testid="ip-location-name"]').fill('E2E测试机房');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    const ipRow = page.locator('tbody tr', { hasText: '198.51.100.0/24' }).first();
    await ipRow.waitFor({ state: 'visible', timeout: 8000 });
    check(true, 'ip location range created via UI');
    await page.locator('[data-testid="ip-location-lookup-input"]').fill(e2eIpHint);
    await page.locator('[data-testid="ip-location-lookup-btn"]').click();
    const lookupResult = page.locator('[data-testid="ip-location-lookup-result"]');
    await lookupResult.waitFor({ state: 'visible', timeout: 5000 });
    const lookupText = await lookupResult.innerText();
    check(lookupText.includes('E2E测试机房') && lookupText.includes('198.51.100.0/24'), 'ip location lookup via UI');
  } catch (error) {
    fail('ip location UI scenario', error.message);
  }

  // V7：数据备份页面
  try {
    await page.goto(`${frontendUrl}/monitor/backup`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="backup-create"]').click();
    check(await waitToast('备份成功'), 'database backup created via UI');
    const backupRow = page.locator('tbody tr', { hasText: '.db3' }).first();
    await backupRow.waitFor({ state: 'visible', timeout: 8000 });
    const backupText = await backupRow.innerText();
    check(backupText.includes('下载') && backupText.includes('恢复') && backupText.includes('删除'), 'backup row actions rendered');
  } catch (error) {
    fail('database backup UI scenario', error.message);
  }

  // V4：短信发送页面
  try {
    await page.goto(`${frontendUrl}/system/sms`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="sms-phone"]').fill('13800138000');
    await page.locator('[data-testid="sms-content"]').fill('E2E 验证码 123456');
    await page.locator('[data-testid="sms-send"]').click();
    check(await waitToast('发送成功'), 'sms sent via UI');
    const smsRow = page.locator('tbody tr', { hasText: 'E2E 验证码 123456' }).first();
    await smsRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await smsRow.innerText()).includes('成功'), 'sms log visible via UI');
  } catch (error) {
    fail('sms UI scenario', error.message);
  }

  // 机器人通知页面
  try {
    await page.goto(`${frontendUrl}/system/robot`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(500);
    await page.locator('[data-testid="robot-send"]').click();
    await page.locator('[data-testid="robot-result"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="robot-result"]').innerText()).includes('Log'), 'robot notify test via UI');
  } catch (error) {
    fail('robot notify UI scenario', error.message);
  }

  // 在线表单：创建定义、动态填写并提交、查看数据
  try {
    await page.goto(`${frontendUrl}/system/form`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="form-create"]').click();
    await page.locator('[data-testid="form-designer"]').waitFor({ state: 'visible', timeout: 8000 });
    check((await page.locator('._fc-designer').count()) === 1, 'form FormCreate designer rendered');
    check((await page.locator('._fc-l-item').count()) >= 20, 'form designer upgraded component library rendered');
    await page.locator('[data-testid="form-name"]').fill('E2E 在线表单');
    await page.locator('[data-testid="form-code"]').fill(`e2e_form_${Date.now()}`);
    // 从左侧组件库点击添加输入框，并在右侧属性面板设置字段 ID 与标题
    await page.locator('._fc-l-item', { hasText: '输入框' }).first().click();
    await page.waitForTimeout(400);
    const designerProps = page.locator('._fc-r .ant-form-item');
    await designerProps.filter({ hasText: '字段 ID' }).locator('input').first().fill('f_name');
    await designerProps.filter({ hasText: '字段名称' }).locator('input').first().fill('姓名');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('新增成功'), 'online form created via UI');
    const formRow = page.locator('tbody tr', { hasText: 'E2E 在线表单' }).first();
    await formRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, formRow, '[data-testid="form-fill"]');
    await page.waitForTimeout(900);
    const fillModal = page.locator('.ant-modal:visible').last();
    await fillModal.locator('.ant-form-item').filter({ hasText: '姓名' }).locator('input').first().fill('E2E 表单用户');
    await fillModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('提交成功'), 'online form data submitted via UI');
    await page.waitForTimeout(500);
    await clickRowAction(page, formRow, '[data-testid="form-data"]');
    const dataModal = page.locator('.ant-modal:visible');
    await dataModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(700);
    check((await dataModal.innerText()).includes('E2E 表单用户'), 'online form data visible via UI');
    // 业务关联详情弹窗：从表单数据行打开通用关联弹窗，校验摘要信息与关联标签页渲染
    await dataModal.locator('[data-testid="form-data-association"]').first().click();
    const assocModal = page.locator('.ant-modal:visible').last();
    await assocModal.locator('[data-testid="biz-association-modal"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    const assocText = await assocModal.innerText();
    check(
      assocText.includes('在线表单数据') && assocText.includes('E2E 在线表单'),
      'form data association modal shows summary',
      assocText.slice(0, 120),
    );
    check(
      assocText.includes('审批记录') && assocText.includes('打印记录'),
      'form data association tabs rendered',
    );
    await assocModal.locator('.ant-modal-close').click();
    await page.waitForTimeout(500);
    await dataModal.locator('[data-testid="form-data-edit"]').first().click();
    const editModal = page.locator('.ant-modal:visible').last();
    await editModal.waitFor({ state: 'visible', timeout: 5000 });
    await editModal.locator('.ant-form-item').filter({ hasText: '姓名' }).locator('input').first().fill('E2E 表单用户已编辑');
    await editModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('修改成功'), 'online form data edited via UI');
    await page.waitForTimeout(700);
    check((await dataModal.innerText()).includes('E2E 表单用户已编辑'), 'online form data update visible via UI');
    await dataModal.locator('[data-testid="form-data-delete"]').first().click();
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').click();
    check(await waitToast('删除成功'), 'online form data deleted via UI');
    await page.waitForTimeout(700);
    check(!(await dataModal.innerText()).includes('E2E 表单用户已编辑'), 'online form data removed via UI');
  } catch (error) {
    fail('online form UI scenario', error.message);
  }

  // 图形化审批流程设计器：新建画布添加节点，编辑已有图流程并保存申请变量
  const e2eDesignerFlowName = `E2E 设计器流程 ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/approval/flow`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="flow-create"]').click();
    await page.locator('[data-testid="flow-designer"]').waitFor({ state: 'visible', timeout: 8000 });
    await page.waitForTimeout(500);
    check((await page.locator('.vue-flow__node').count()) >= 2, 'flow designer initial start and end nodes rendered');
    await page.locator('[data-testid="flow-add-approval"]').click();
    await page.waitForTimeout(300);
    check((await page.locator('.vue-flow__node').count()) === 3, 'flow designer adds approval node');
    const nodeNameInput = page.locator('[data-testid^="flow-node-name-"]').first();
    await nodeNameInput.waitFor({ state: 'visible', timeout: 5000 });
    await nodeNameInput.fill('请假审批');
    await page.locator('[data-testid="flow-node-assignee-type"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '发起人本人' })
      .first()
      .click();
    await page.locator('.designer-footer .ant-btn').first().click();
    await page.waitForTimeout(400);

    // 准备一条已连线的图形流程，通过列表“编辑”打开设计器，定义变量后保存验证
    const designerSetup = await page.evaluate(async ({ baseApi, flowName }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const graph = {
        nodes: [
          { id: 'start_1', type: 'start', name: '开始', x: 200, y: 40, props: {} },
          {
            id: 'approval_1',
            type: 'approval',
            name: '请假审批',
            x: 200,
            y: 150,
            props: { approveMode: 'single', assigneeType: 'member', assigneeIds: [1], rejectRule: 'terminate', notifyChannels: ['site'] },
          },
          { id: 'end_1', type: 'end', name: '结束', x: 200, y: 280, props: {} },
        ],
        edges: [
          { id: 'edge_1', source: 'start_1', target: 'approval_1', name: '', condition: null },
          { id: 'edge_2', source: 'approval_1', target: 'end_1', name: '', condition: null },
        ],
      };
      const created = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: flowName,
          code: `e2e_design_${Date.now()}`,
          description: 'e2e graph designer edit',
          nodesJson: '[]',
          graphJson: JSON.stringify(graph),
          variableDefsJson: '[]',
          status: 1,
        }),
      }).then((res) => res.json());
      return { ok: !!created?.data, flowId: created?.data };
    }, { baseApi: apiUrl, flowName: e2eDesignerFlowName });
    check(designerSetup.ok, 'graph flow prepared for designer edit', JSON.stringify(designerSetup));
    await page.reload({ waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    const designerRow = page.locator('tbody tr', { hasText: e2eDesignerFlowName }).first();
    await designerRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, designerRow, '编辑');
    await page.locator('[data-testid="flow-designer"]').waitFor({ state: 'visible', timeout: 8000 });
    await page.waitForTimeout(700);
    check((await page.locator('.vue-flow__node').count()) === 3, 'graph flow loaded into designer with nodes');
    await page.locator('.vue-flow__pane').click({ position: { x: 24, y: 24 } });
    await page.locator('[data-testid="flow-variables"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="flow-add-variable"]').click();
    await page.locator('[data-testid="flow-variable-key-0"]').fill('days');
    await page.locator('[data-testid="flow-variable-label-0"]').fill('请假天数');
    await page.locator('[data-testid="flow-variable-type-0"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '数字' })
      .first()
      .click();
    await page.locator('[data-testid="flow-save"]').click();
    check(await waitToast('修改成功'), 'graphical flow designer saved flow via UI');
    const savedVariable = await page.evaluate(async ({ baseApi, flowId }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const result = await fetch(`${baseApi}/api/approval/flows/${flowId}`, {
        headers: { Authorization: `Bearer ${token}` },
      }).then((res) => res.json());
      const defs = JSON.parse(result?.data?.variableDefsJson || '[]');
      const graph = JSON.parse(result?.data?.graphJson || '{}');
      return {
        hasDays: Array.isArray(defs) && defs.some((item) => item.key === 'days' && item.label === '请假天数' && item.type === 'number'),
        nodeCount: Array.isArray(graph?.nodes) ? graph.nodes.length : 0,
        edgeCount: Array.isArray(graph?.edges) ? graph.edges.length : 0,
      };
    }, { baseApi: apiUrl, flowId: designerSetup.flowId });
    check(savedVariable.hasDays && savedVariable.nodeCount === 3 && savedVariable.edgeCount === 2, 'designer save persists graph and variable definitions', JSON.stringify(savedVariable));
  } catch (error) {
    fail('approval flow designer UI scenario', error.message);
  }

  // 审批中心：固定变量控件（历史条件流程派生定义、图形流程必填校验与默认值、无变量流程隐藏变量区）
  const e2eApprovalTitle = `E2E 条件审批 ${Date.now()}`;
  const e2eApprovalFlowName = `E2E 条件审批流程 ${Date.now()}`;
  const e2eFixedFlowName = `E2E 固定变量流程 ${Date.now()}`;
  const e2ePlainFlowName = `E2E 普通审批流程 ${Date.now()}`;
  try {
    // 准备三类流程：历史条件流程（无变量定义，由后端推导兼容定义）、图形固定变量流程、无变量普通流程
    await page.goto(`${frontendUrl}/approval/instance`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    const flowSetup = await page.evaluate(async ({ baseApi, flowName, fixedFlowName, plainFlowName }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const createFlow = (body) => fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify(body),
      }).then((res) => res.json());
      const historyNode = {
        name: '条件审批',
        mode: 'any',
        approvers: [1],
        cc: [],
        condition: { field: 'days', operator: 'gt', value: 1 },
      };
      const fixedGraph = {
        nodes: [
          { id: 'start_1', type: 'start', name: '开始', x: 200, y: 40, props: {} },
          {
            id: 'approval_1',
            type: 'approval',
            name: '固定变量审批',
            x: 200,
            y: 150,
            props: { approveMode: 'single', assigneeType: 'member', assigneeIds: [1], rejectRule: 'terminate', notifyChannels: ['site'] },
          },
          { id: 'end_1', type: 'end', name: '结束', x: 200, y: 280, props: {} },
        ],
        edges: [
          { id: 'edge_1', source: 'start_1', target: 'approval_1', name: '', condition: null },
          { id: 'edge_2', source: 'approval_1', target: 'end_1', name: '', condition: null },
        ],
      };
      const fixedDefs = [
        { key: 'days', label: '请假天数', type: 'number', required: true, defaultValue: 3, options: [] },
        { key: 'leaveType', label: '请假类型', type: 'string', required: true, defaultValue: '年假', options: ['年假', '病假'] },
        { key: 'urgent', label: '是否加急', type: 'boolean', required: false, options: [] },
        { key: 'handovers', label: '交接事项', type: 'list', required: false, options: ['A', 'B'] },
      ];
      const plainNode = { name: '普通审批', mode: 'any', approvers: [1], cc: [] };
      const createdHistory = await createFlow({
        name: flowName,
        code: `e2e_cond_${Date.now()}`,
        description: 'e2e approval historical condition compatibility',
        nodesJson: JSON.stringify([historyNode]),
        status: 1,
      });
      const createdFixed = await createFlow({
        name: fixedFlowName,
        code: `e2e_fixed_${Date.now()}`,
        description: 'e2e approval fixed variable definitions',
        nodesJson: '[]',
        graphJson: JSON.stringify(fixedGraph),
        variableDefsJson: JSON.stringify(fixedDefs),
        status: 1,
      });
      const createdPlain = await createFlow({
        name: plainFlowName,
        code: `e2e_plain_${Date.now()}`,
        description: 'e2e approval without variables',
        nodesJson: JSON.stringify([plainNode]),
        status: 1,
      });
      return { ok: !!(createdHistory?.data && createdFixed?.data && createdPlain?.data), createdHistory, createdFixed, createdPlain };
    }, { baseApi: apiUrl, flowName: e2eApprovalFlowName, fixedFlowName: e2eFixedFlowName, plainFlowName: e2ePlainFlowName });
    check(flowSetup.ok, 'e2e approval flows prepared via API', JSON.stringify(flowSetup));
    await page.reload({ waitUntil: 'networkidle' });
    await page.waitForTimeout(600);

    // 场景一：历史条件流程（无变量定义）按节点条件推导固定字段，申请人不能新增或修改变量名
    await page.locator('[data-testid="approval-start"]').click();
    const startModal = page.locator('.ant-modal:visible', { hasText: '发起审批申请' }).last();
    await startModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="approval-flow-select"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: e2eApprovalFlowName })
      .first()
      .click();
    await page.locator('[data-testid="approval-variable-hint"]').waitFor({ state: 'visible', timeout: 5000 });
    const approvalHintText = await page.locator('[data-testid="approval-variable-hint"]').innerText();
    check(approvalHintText.includes('条件分支'), 'approval hint shown for historical conditional flow', approvalHintText.slice(0, 80));
    await page.locator('[data-testid="approval-variable-item-days"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="approval-variables-key-0"]').count()) === 0,
      'approval variables rendered as fixed controls without free key inputs',
    );
    await page.locator('[data-testid="approval-title"]').fill(e2eApprovalTitle);
    await page
      .locator('[data-testid="approval-variable-days"] input, input[data-testid="approval-variable-days"]')
      .first()
      .fill('2');
    await startModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('发起成功'), 'approval started with derived fixed variable for historical flow');
    const approvalRow = page.locator('tbody tr', { hasText: e2eApprovalTitle }).first();
    await approvalRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, approvalRow, '详情');
    await page.locator('[data-testid="approval-variable-list"]').waitFor({ state: 'visible', timeout: 5000 });
    const approvalVariableText = await page.locator('[data-testid="approval-variable-list"]').innerText();
    check(
      approvalVariableText.includes('days') && approvalVariableText.includes('2'),
      'approval detail shows readable variable rows',
      approvalVariableText.slice(0, 80),
    );
    await page.keyboard.press('Escape');
    await page.waitForTimeout(400);

    // 场景二：图形固定变量流程按中文名称渲染数字/下拉/是否/多选控件，并执行默认值回填与必填校验
    await page.locator('[data-testid="approval-start"]').click();
    const fixedModal = page.locator('.ant-modal:visible', { hasText: '发起审批申请' }).last();
    await fixedModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="approval-flow-select"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: e2eFixedFlowName })
      .first()
      .click();
    await page.locator('[data-testid="approval-variable-item-days"]').waitFor({ state: 'visible', timeout: 5000 });
    const fixedVariableText = await page.locator('[data-testid="approval-variables"]').innerText();
    check(
      fixedVariableText.includes('请假天数') && fixedVariableText.includes('请假类型') &&
        fixedVariableText.includes('是否加急') && fixedVariableText.includes('交接事项'),
      'fixed variable labels rendered in Chinese',
      fixedVariableText.slice(0, 120),
    );
    const daysInput = page
      .locator('[data-testid="approval-variable-days"] input, input[data-testid="approval-variable-days"]')
      .first();
    check((await daysInput.inputValue()) === '3', 'fixed variable default value prefilled');
    await page.locator('[data-testid="approval-title"]').fill(`E2E 固定变量审批 ${Date.now()}`);
    await daysInput.fill('');
    await fixedModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('请填写「请假天数」'), 'fixed variable required validation blocks submission');
    await daysInput.fill('4');
    await page.locator('[data-testid="approval-variable-leaveType"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '病假' })
      .first()
      .click();
    await page.locator('[data-testid="approval-variable-urgent"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '是' })
      .first()
      .click();
    await page.locator('[data-testid="approval-variable-handovers"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: 'A' })
      .first()
      .click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: 'B' })
      .first()
      .click();
    await fixedModal.locator('.ant-modal-title').click();
    await fixedModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('发起成功'), 'approval started with fixed variable controls');

    // 场景三：无变量无条件的流程隐藏整个申请变量区
    await page.locator('[data-testid="approval-start"]').click();
    const plainModal = page.locator('.ant-modal:visible', { hasText: '发起审批申请' }).last();
    await plainModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="approval-flow-select"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: e2ePlainFlowName })
      .first()
      .click();
    await page.waitForTimeout(400);
    check(
      (await plainModal.locator('[data-testid="approval-variables"]').count()) === 0 &&
        (await plainModal.locator('[data-testid="approval-variable-hint"]').count()) === 0,
      'variable section hidden for flow without variables or conditions',
    );
    await page.keyboard.press('Escape');
    await page.waitForTimeout(400);
  } catch (error) {
    fail('approval instance UI scenario', error.message);
  }

  // V49 审批流产品化增强：流程发布状态、版本回滚、分类管理、审批评论与实例运行控制
  try {
    const versionFlowName = `E2E 版本流程 ${Date.now()}`;
    const versionCategoryName = `E2E 分类 ${Date.now()}`;
    const versionSetup = await page.evaluate(async ({ baseApi, flowName }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const code = `e2e_version_${Date.now()}`;
      const create = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: flowName,
          code,
          description: 'e2e version flow',
          nodesJson: JSON.stringify([{ name: '版本审批', mode: 'any', approvers: [1], cc: [] }]),
          status: 1,
          formType: 'blank',
        }),
      }).then((res) => res.json());
      const update = await fetch(`${baseApi}/api/approval/flows/${create.data}`, {
        method: 'PUT',
        headers,
        body: JSON.stringify({
          name: flowName,
          code,
          description: 'e2e version flow v2',
          nodesJson: JSON.stringify([{ name: '版本审批二', mode: 'any', approvers: [1], cc: [] }]),
          status: 1,
          formType: 'blank',
        }),
      }).then((res) => res.json());
      return { ok: !!create?.data && update?.code === 200, flowId: create?.data, name: flowName };
    }, { baseApi: apiUrl, flowName: versionFlowName });
    check(versionSetup.ok, 'approval version test flow prepared via API', JSON.stringify(versionSetup));
    await page.goto(`${frontendUrl}/approval/flow`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const versionRow = page.locator('tbody tr', { hasText: versionFlowName }).first();
    await versionRow.waitFor({ state: 'visible', timeout: 8000 });
    const dirtyRowText = await versionRow.innerText();
    check(dirtyRowText.includes('有更新未发布'), 'flow list shows unpublished changes state', dirtyRowText.slice(0, 120));
    await clickRowAction(page, versionRow, '发布');
    check(await waitToast('发布成功'), 'flow published from list action');
    await page.waitForTimeout(700);
    const publishedRowText = await page.locator('tbody tr', { hasText: versionFlowName }).first().innerText();
    check(publishedRowText.includes('已发布 v2'), 'flow list shows published version after publish', publishedRowText.slice(0, 120));
    await clickRowAction(page, page.locator('tbody tr', { hasText: versionFlowName }).first(), '版本');
    const versionModal = page.locator('.ant-modal:visible', { hasText: '版本记录' }).last();
    await versionModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    const versionModalText = await versionModal.innerText();
    check(versionModalText.includes('v2') && versionModalText.includes('v1'), 'version history modal lists published versions', versionModalText.slice(0, 120));
    await versionModal.locator('[data-testid="flow-rollback"]').filter({ visible: true }).first().click();
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').last().click();
    check(await waitToast('回滚成功'), 'flow rollback creates new version via UI');
    await page.waitForTimeout(700);
    const rolledModalText = await versionModal.innerText();
    check(rolledModalText.includes('v3'), 'version history modal shows rollback version v3', rolledModalText.slice(0, 120));
    await versionModal.locator('.ant-modal-close').click();
    await versionModal.waitFor({ state: 'hidden', timeout: 5000 });
    await page.waitForTimeout(400);

    await page.locator('[data-testid="flow-category-manage"]').click();
    const categoryModal = page.locator('.ant-modal:visible', { hasText: '流程分类管理' }).last();
    await categoryModal.waitFor({ state: 'visible', timeout: 5000 });
    await categoryModal.locator('[data-testid="category-add"]').click();
    await categoryModal.locator('[data-testid="category-name"]').fill(versionCategoryName);
    await categoryModal.locator('[data-testid="category-code"]').fill(`e2e_cat_${Date.now()}`);
    await categoryModal.locator('[data-testid="category-save"]').click();
    check(await waitToast('新增成功'), 'approval category created via UI');
    await page.waitForTimeout(500);
    check((await categoryModal.innerText()).includes(versionCategoryName), 'approval category appears in management table');
    await categoryModal.locator('.ant-modal-close').click();
    await categoryModal.waitFor({ state: 'hidden', timeout: 5000 });
    await page.waitForTimeout(400);
  } catch (error) {
    fail('approval version and category UI scenario', error.message);
  }

  // V49 审批中心：评论、暂停/恢复/取消与删除闭环
  const runtimeApprovalTitle = `E2E 运行控制审批 ${Date.now()}`;
  const runtimeCommentText = `E2E 评论 ${Date.now()}`;
  try {
    const runtimeSetup = await page.evaluate(async ({ baseApi, title }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const flow = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: `E2E 运行流程 ${Date.now()}`,
          code: `e2e_runtime_${Date.now()}`,
          description: 'e2e runtime controls',
          nodesJson: JSON.stringify([{ name: '运行审批', mode: 'any', approvers: [1], cc: [] }]),
          status: 1,
        }),
      }).then((res) => res.json());
      const started = await fetch(`${baseApi}/api/approval/instances`, {
        method: 'POST',
        headers,
        body: JSON.stringify({ flowId: flow.data, title, content: 'runtime e2e' }),
      }).then((res) => res.json());
      return { ok: !!flow?.data && !!started?.data?.id, flowId: flow?.data, instanceId: started?.data?.id };
    }, { baseApi: apiUrl, title: runtimeApprovalTitle });
    check(runtimeSetup.ok, 'approval runtime test instance prepared via API', JSON.stringify(runtimeSetup));
    await page.goto(`${frontendUrl}/approval/instance`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const runtimeRow = page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first();
    await runtimeRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, runtimeRow, '详情');
    const detailDrawer = page.locator('.ant-drawer:visible').last();
    await detailDrawer.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="approval-comment-input"]').fill(runtimeCommentText);
    await page.locator('[data-testid="approval-comment-submit"]').click();
    check(await waitToast('评论成功'), 'approval comment submitted from detail drawer');
    await page.waitForTimeout(600);
    check((await detailDrawer.innerText()).includes(runtimeCommentText), 'approval comment rendered in detail drawer');
    await detailDrawer.locator('.ant-drawer-close').click();
    await page.waitForTimeout(500);

    await clickRowAction(page, runtimeRow, '暂停');
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-primary').last().click();
    check(await waitToast('已暂停'), 'approval paused via UI');
    await page.waitForTimeout(600);
    const pausedRowText = await page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first().innerText();
    check(pausedRowText.includes('已暂停'), 'approval row shows paused status', pausedRowText.slice(0, 120));
    await clickRowAction(page, page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first(), '恢复');
    check(await waitToast('已恢复'), 'approval resumed via UI');
    await page.waitForTimeout(600);
    await clickRowAction(page, page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first(), '取消');
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').last().click();
    check(await waitToast('已取消'), 'approval cancelled via UI');
    await page.waitForTimeout(600);
    const cancelledRowText = await page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first().innerText();
    check(cancelledRowText.includes('已取消'), 'approval row shows cancelled status', cancelledRowText.slice(0, 120));
    await clickRowAction(page, page.locator('tbody tr', { hasText: runtimeApprovalTitle }).first(), '删除');
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').last().click();
    check(await waitToast('删除成功'), 'approval deleted via UI');
    await page.waitForTimeout(700);
    check((await page.locator('tbody tr', { hasText: runtimeApprovalTitle }).count()) === 0, 'deleted approval removed from list');
  } catch (error) {
    fail('approval runtime controls and comment UI scenario', error.message);
  }

  // V50 审批进阶：设计器超时处理与字段权限配置、审批中心委托代理弹窗
  try {
    const advancedFlowName = `E2E 超时权限流程 ${Date.now()}`;
    const advancedSetup = await page.evaluate(async ({ baseApi, flowName }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const vars = [
        { key: 'days', label: '请假天数', type: 'number', required: false, defaultValue: null, options: [] },
      ];
      const graph = {
        nodes: [
          { id: 'start_1', type: 'start', name: '开始', x: 200, y: 40, props: {} },
          {
            id: 'approval_1',
            type: 'approval',
            name: '超时权限审批',
            x: 200,
            y: 150,
            props: {
              approveMode: 'single',
              assigneeType: 'member',
              assigneeIds: [1],
              rejectRule: 'terminate',
              notifyChannels: ['site'],
              timeoutAction: 'remind',
              timeoutHours: 24,
              fieldPermissions: [{ field: 'days', access: 'readonly' }],
            },
          },
          { id: 'end_1', type: 'end', name: '结束', x: 200, y: 280, props: {} },
        ],
        edges: [
          { id: 'edge_1', source: 'start_1', target: 'approval_1', name: '', condition: null },
          { id: 'edge_2', source: 'approval_1', target: 'end_1', name: '', condition: null },
        ],
      };
      const created = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: flowName,
          code: `e2e_advanced_${Date.now()}`,
          description: 'e2e timeout and field permissions',
          nodesJson: '[]',
          graphJson: JSON.stringify(graph),
          variableDefsJson: JSON.stringify(vars),
          status: 1,
        }),
      }).then((res) => res.json());
      return { ok: !!created?.data, flowId: created?.data };
    }, { baseApi: apiUrl, flowName: advancedFlowName });
    check(advancedSetup.ok, 'advanced approval flow prepared via API', JSON.stringify(advancedSetup));
    await page.goto(`${frontendUrl}/approval/flow`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const advancedRow = page.locator('tbody tr', { hasText: advancedFlowName }).first();
    await advancedRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, advancedRow, '编辑');
    await page.locator('[data-testid="flow-designer"]').waitFor({ state: 'visible', timeout: 8000 });
    await page.waitForTimeout(600);
    await page.locator('.vue-flow__node').filter({ hasText: '超时权限审批' }).first().click();
    await page.waitForTimeout(300);
    check((await page.locator('[data-testid="flow-node-timeout-action"]').count()) === 1, 'designer approval node shows timeout action control');
    await page.locator('.props-tabs .ant-tabs-tab').filter({ hasText: '字段权限' }).first().click();
    await page.waitForTimeout(300);
    check(
      (await page.locator('[data-testid="flow-add-field-permission"]').count()) === 1 &&
        (await page.locator('.props-tabs').innerText()).includes('只读'),
      'designer approval node field permission tab loads configured row',
    );
    await page.locator('.designer-footer .ant-btn').first().click();
    await page.waitForTimeout(400);

    await page.goto(`${frontendUrl}/approval/instance`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="approval-delegation"]').click();
    const delegationModal = page.locator('.ant-modal:visible', { hasText: '审批委托代理' }).last();
    await delegationModal.waitFor({ state: 'visible', timeout: 5000 });
    await delegationModal.locator('[data-testid="delegation-add"]').click();
    await delegationModal.locator('[data-testid="delegation-form"]').waitFor({ state: 'visible', timeout: 5000 });
    await delegationModal.locator('[data-testid="delegation-save"]').click();
    check(await waitToast('请选择代理人'), 'delegation form validates required delegatee');
    check((await delegationModal.locator('[data-testid="delegation-form"]').count()) === 1, 'delegation modal opens and renders form');
    await delegationModal.locator('.ant-modal-close').click();
    await delegationModal.waitFor({ state: 'hidden', timeout: 5000 });
  } catch (error) {
    fail('approval timeout field permission and delegation UI scenario', error.message);
  }

  // V51 发起流程中心与独立任务页：绑定表单渲染发起、我发起的、待办任务、已办任务与抄送我的
  try {
    const startCenterTitle = `E2E 绑定表单发起 ${Date.now()}`;
    const startCenterSetup = await page.evaluate(async ({ baseApi }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const schema = [
        { key: 'days', label: '请假天数', type: 'number', required: true, options: [] },
        { key: 'reason', label: '请假事由', type: 'text', required: false, options: [] },
      ];
      const form = await fetch(`${baseApi}/api/system/forms`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: `E2E 绑定表单 ${Date.now()}`,
          code: `e2e_bound_form_${Date.now()}`,
          schemaJson: JSON.stringify(schema),
          status: 1,
        }),
      }).then((res) => res.json());
      const flow = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: `E2E 发起中心流程 ${Date.now()}`,
          code: `e2e_start_flow_${Date.now()}`,
          description: 'e2e start center bound form',
          nodesJson: JSON.stringify([{ name: '绑定审批', mode: 'any', approvers: [1], cc: [] }]),
          status: 1,
          formType: 'custom',
          formId: form?.data,
        }),
      }).then((res) => res.json());
      return { ok: !!form?.data && !!flow?.data, formId: form?.data, flowId: flow?.data };
    }, { baseApi: apiUrl });
    check(startCenterSetup.ok, 'start center bound form flow prepared via API', JSON.stringify(startCenterSetup));
    await page.goto(`${frontendUrl}/approval/start`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const startFlowCard = page.locator(`[data-testid="start-center-flow-${startCenterSetup.flowId}"]`);
    await startFlowCard.waitFor({ state: 'visible', timeout: 8000 });
    check(
      (await page.locator('[data-testid="start-center-total"]').count()) === 1 &&
        (await page.locator('[data-testid="start-center-published"]').count()) === 1,
      'start center renders summary cards',
    );
    await page.locator(`[data-testid="start-center-start-${startCenterSetup.flowId}"]`).click();
    const startModal = page.locator('.ant-modal:visible', { hasText: '发起流程' }).last();
    await startModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="start-center-field-days"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await startModal.innerText()).includes('请假天数'), 'start center renders bound form fields in start modal');
    await page.locator('[data-testid="start-center-title"]').fill(startCenterTitle);
    const daysInput = page.locator('[data-testid="start-center-field-days"] input').first();
    await daysInput.fill('2');
    await startModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('发起成功'), 'start approval from start center bound form');
    await page.waitForTimeout(900);
    await page.goto(`${frontendUrl}/approval/mine`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const mineRow = page.locator('tbody tr', { hasText: startCenterTitle }).first();
    await mineRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await page.locator('[data-testid="task-center-mine"]').count()) === 1, 'my started page lists new instance with stats');
    await page.goto(`${frontendUrl}/approval/todo`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const todoRow = page.locator('tbody tr', { hasText: startCenterTitle }).first();
    await todoRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await todoRow.innerText()).includes('绑定审批'), 'todo task page shows pending approval task');
    await clickRowAction(page, todoRow, '通过');
    const approveModal = page.locator('.ant-modal:visible', { hasText: '通过审批' }).last();
    await approveModal.waitFor({ state: 'visible', timeout: 5000 });
    await approveModal.locator('textarea').fill('E2E 独立待办通过');
    await approveModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('已通过'), 'approval handled from standalone todo page');
    await page.goto(`${frontendUrl}/approval/done`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const doneRow = page.locator('tbody tr', { hasText: startCenterTitle }).first();
    await doneRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await doneRow.innerText()).includes('已通过'), 'done task page lists handled task result');
    await page.goto(`${frontendUrl}/approval/cc`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    check(
      (await page.locator('[data-testid="task-center-cc"]').count()) === 1 &&
        (await page.locator('[data-testid="task-center-stats"]').innerText()).includes('抄送我的'),
      'cc page renders stats and list container',
    );
  } catch (error) {
    fail('approval start center and standalone task pages UI scenario', error.message);
  }

  // V52 审批人解析扩展：发起人自选审批人在发起中心渲染选择控件并提交
  try {
    const initiatorSelectTitle = `E2E 自选审批人 ${Date.now()}`;
    const initiatorSetup = await page.evaluate(async ({ baseApi }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const graph = {
        nodes: [
          { id: 'start_1', type: 'start', name: '开始', x: 200, y: 40, props: {} },
          {
            id: 'approval_1',
            type: 'approval',
            name: '自选审批',
            x: 200,
            y: 150,
            props: {
              approveMode: 'single',
              assigneeType: 'initiator_select',
              rejectRule: 'terminate',
              notifyChannels: ['site'],
              sequential: false,
              noApproverPolicy: 'auto_approve',
            },
          },
          { id: 'end_1', type: 'end', name: '结束', x: 200, y: 280, props: {} },
        ],
        edges: [
          { id: 'edge_1', source: 'start_1', target: 'approval_1', name: '', condition: null },
          { id: 'edge_2', source: 'approval_1', target: 'end_1', name: '', condition: null },
        ],
      };
      const created = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: `E2E 自选流程 ${Date.now()}`,
          code: `e2e_select_${Date.now()}`,
          description: 'e2e initiator select',
          nodesJson: '[]',
          graphJson: JSON.stringify(graph),
          variableDefsJson: '[]',
          status: 1,
        }),
      }).then((res) => res.json());
      return { ok: !!created?.data, flowId: created?.data };
    }, { baseApi: apiUrl });
    check(initiatorSetup.ok, 'initiator select flow prepared via API', JSON.stringify(initiatorSetup));
    await page.goto(`${frontendUrl}/approval/start`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    await page.locator(`[data-testid="start-center-start-${initiatorSetup.flowId}"]`).click();
    const selectModal = page.locator('.ant-modal:visible', { hasText: '发起流程' }).last();
    await selectModal.waitFor({ state: 'visible', timeout: 5000 });
    const selector = page.locator('[data-testid="start-center-initiator-approval_1"]');
    await selector.waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="start-center-initiator-selectors"]').count()) === 1, 'start center renders initiator select approver control');
    await selector.click();
    await page.waitForTimeout(300);
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'admin' }).first().click();
    await page.locator('[data-testid="start-center-title"]').fill(initiatorSelectTitle);
    await selectModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('发起成功'), 'start approval with initiator selected approver succeeds');
    await page.waitForTimeout(600);
    await page.goto(`${frontendUrl}/approval/mine`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    const initiatorRow = page.locator('tbody tr', { hasText: initiatorSelectTitle }).first();
    await initiatorRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await page.locator('tbody tr', { hasText: initiatorSelectTitle }).count()) >= 1, 'initiator selected approval appears in my started list');
  } catch (error) {
    fail('approval initiator select UI scenario', error.message);
  }

  // V53 文档中心：分类树与统计、上传文档、分享、回收站恢复
  try {
    const e2eDocTitle = `E2E 文档 ${Date.now()}`;
    await page.goto(`${frontendUrl}/system/doc`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(800);
    check(
      (await page.locator('[data-testid="doc-stats"]').count()) === 1 &&
        (await page.locator('[data-testid="doc-category-add"]').count()) === 1,
      'document center renders stats and category tree',
    );
    await page.locator('[data-testid="doc-create"]').click();
    const docModal = page.locator('.ant-modal:visible', { hasText: '上传文档' }).last();
    await docModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="doc-title"]').fill(e2eDocTitle);
    await docModal.locator('input[type="file"]').setInputFiles({
      name: 'e2e-doc.txt',
      mimeType: 'text/plain',
      buffer: Buffer.from('E2E document center content'),
    });
    await docModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('上传成功'), 'document uploaded from document center UI');
    await page.waitForTimeout(800);
    const docRow = page.locator('tbody tr', { hasText: e2eDocTitle }).first();
    await docRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await docRow.innerText()).includes('已发布'), 'uploaded document appears in list');
    await clickRowAction(page, docRow, '分享');
    const shareModal = page.locator('.ant-modal:visible', { hasText: '文档分享' }).last();
    await shareModal.waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="doc-share-create"]').click();
    check(await waitToast('分享创建成功'), 'document share link created from UI');
    await page.waitForTimeout(400);
    await shareModal.locator('.ant-modal-close').click();
    await shareModal.waitFor({ state: 'hidden', timeout: 5000 });
    await page.waitForTimeout(400);
    const docRow2 = page.locator('tbody tr', { hasText: e2eDocTitle }).first();
    await clickRowAction(page, docRow2, '删除');
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
    check(await waitToast('已移入回收站'), 'document moved to recycle bin via UI');
    await page.waitForTimeout(500);
    await page.locator('[data-testid="doc-recycle-toggle"]').click();
    await page.waitForTimeout(800);
    const recycleRow = page.locator('tbody tr', { hasText: e2eDocTitle }).first();
    await recycleRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, recycleRow, '恢复');
    await page.locator('.ant-modal-confirm .ant-btn-primary').last().click();
    check(await waitToast('已恢复'), 'document restored from recycle bin via UI');
  } catch (error) {
    fail('document center UI scenario', error.message);
  }

  // 租户单据流程配置页：新增配置并验证条件字段来自菜单绑定表/视图字段
  const e2eDocFlowFormName = `E2E 单据流程表单 ${Date.now()}`;
  const e2eDocFlowName = `E2E 单据流程配置 ${Date.now()}`;
  try {
    await page.goto(`${frontendUrl}/approval/instance`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(400);
    const docFlowSetup = await page.evaluate(async ({ baseApi, formName, docFlowName }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const schema = [
        { key: 'amount', label: '报销金额', type: 'number', required: false, options: [] },
        { key: 'reason', label: '报销事由', type: 'text', required: false, options: [] },
      ];
      const form = await fetch(`${baseApi}/api/system/forms`, {
        method: 'POST',
        headers,
        body: JSON.stringify({ name: formName, code: `e2e_df_form_${Date.now()}`, schemaJson: JSON.stringify(schema), status: 1 }),
      }).then((res) => res.json());
      const nodes = [{ name: '单据审批', mode: 'any', approvers: [1], cc: [] }];
      const flow = await fetch(`${baseApi}/api/approval/flows`, {
        method: 'POST',
        headers,
        body: JSON.stringify({ name: docFlowName, code: `e2e_df_flow_${Date.now()}`, nodesJson: JSON.stringify(nodes), status: 1 }),
      }).then((res) => res.json());
      return { ok: !!form?.data && !!flow?.data, formId: form?.data, flowId: flow?.data, docFlowName };
    }, { baseApi: apiUrl, formName: e2eDocFlowFormName, docFlowName: e2eDocFlowName });
    check(docFlowSetup.ok, 'doc flow test form and flow prepared via API', JSON.stringify(docFlowSetup));
    await page.goto(`${frontendUrl}/approval/doc-flow`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="docflow-create"]').click();
    const docModal = page.locator('.ant-modal:visible', { hasText: '新增单据流程配置' }).last();
    await docModal.waitFor({ state: 'visible', timeout: 5000 });
    // 单据类型下拉需包含“系统菜单”，选择后展示菜单管理页面选择器
    await docModal.locator('[data-testid="docflow-doctype"]').click();
    await page.waitForTimeout(300);
    const docTypeOptionTexts = await page.locator('.ant-select-dropdown:visible .ant-select-item-option').allInnerTexts();
    check(docTypeOptionTexts.some((text) => text.includes('系统菜单')), 'doc flow doc type dropdown includes system menu');
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '系统菜单' })
      .first()
      .click();
    await page.waitForTimeout(400);
    await docModal.locator('[data-testid="docflow-menu-doc"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await docModal.locator('[data-testid="docflow-menu-doc"]').count()) === 1, 'system menu doc type shows menu selector');
    // 切回在线表单继续验证条件字段来自菜单绑定表
    await docModal.locator('[data-testid="docflow-doctype"]').click();
    await page.waitForTimeout(300);
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '在线表单' })
      .first()
      .click();
    await page.waitForTimeout(400);
    await docModal.locator('[data-testid="docflow-form"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: e2eDocFlowFormName })
      .first()
      .click();
    await docModal.locator('[data-testid="docflow-docname"]').fill(e2eDocFlowName);
    await docModal.locator('[data-testid="docflow-flow"]').click();
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: docFlowSetup.docFlowName })
      .first()
      .click();
    await page.waitForTimeout(500);
    await docModal.locator('[data-testid="docflow-menu"]').click();
    await page.waitForTimeout(300);
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '用户管理' })
      .first()
      .click();
    await page.waitForTimeout(600);
    await docModal.locator('[data-testid="docflow-add-condition"]').click();
    await page.waitForTimeout(500);
    const fieldSelect = docModal.locator('[data-testid="docflow-condition-field-0"]');
    await fieldSelect.click();
    await page.waitForTimeout(300);
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').first().click();
    await page.waitForTimeout(200);
    await docModal.locator('[data-testid="docflow-condition-value-0"]').fill('1');
    await docModal.locator('.ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('新增成功'), 'doc approval flow config created via UI');
    const docRow = page.locator('tbody tr', { hasText: e2eDocFlowName }).first();
    await docRow.waitFor({ state: 'visible', timeout: 8000 });
    check((await docRow.innerText()).includes('启用走流程'), 'doc approval flow row shows enabled state');
  } catch (error) {
    fail('doc approval flow UI scenario', error.message);
  }

  // 支付管理
  try {
    await page.goto(`${frontendUrl}/system/pay`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="pay-create"]').click();
    await page.locator('[data-testid="pay-subject"]').fill('E2E 支付商品');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('下单成功'), 'pay order created via UI');
    const payRow = page.locator('tbody tr', { hasText: 'E2E 支付商品' }).first();
    await payRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, payRow, '[data-testid="pay-mock"]');
    check(await waitToast('支付成功'), 'pay mock pay via UI');
    await page.waitForTimeout(700);
    await clickRowAction(page, payRow, '[data-testid="pay-refund"]');
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').click();
    check(await waitToast('退款成功'), 'pay refund via UI');
    await page.waitForTimeout(600);
    // 业务关联详情与打印记录展示：通过接口为当前支付订单创建打印模板并渲染一条带业务关联的打印记录
    const payPrintSetup = await page.evaluate(async ({ baseApi }) => {
      const token = localStorage.getItem('lunarxanadu_access_token');
      const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' };
      const listRes = await fetch(
        `${baseApi}/api/pay/orders?pageIndex=1&pageSize=20&keyword=${encodeURIComponent('E2E 支付商品')}`,
        { headers },
      ).then((res) => res.json());
      const order = (listRes?.data?.items || []).find((item) => item.subject === 'E2E 支付商品');
      if (!order) return { ok: false, step: 'order' };
      const code = `e2e_biz_print_${Date.now()}`;
      const created = await fetch(`${baseApi}/api/system/print-templates`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          name: 'E2E 关联打印模板',
          code,
          content: '<div>{{title}}</div>',
          remark: 'e2e biz print',
          status: 1,
        }),
      }).then((res) => res.json());
      const templateId = created?.data;
      if (!templateId) return { ok: false, step: 'template', created };
      const rendered = await fetch(`${baseApi}/api/system/print-templates/render`, {
        method: 'POST',
        headers,
        body: JSON.stringify({
          templateId,
          variables: { title: 'E2E 关联打印' },
          bizType: 'pay_order',
          bizId: order.id,
        }),
      }).then((res) => res.json());
      return { ok: !!rendered?.data?.html, orderId: order.id, templateId };
    }, { baseApi: apiUrl });
    check(payPrintSetup.ok, 'pay order print record prepared via API', JSON.stringify(payPrintSetup));
    await clickRowAction(page, payRow, '[data-testid="pay-association"]');
    const payAssocModal = page.locator('.ant-modal:visible').last();
    await payAssocModal.locator('[data-testid="biz-association-modal"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    check((await payAssocModal.innerText()).includes('支付订单'), 'pay association modal shows summary');
    await payAssocModal.locator('.ant-tabs-tab', { hasText: '打印记录' }).click();
    await page.waitForTimeout(400);
    const printTableText = await payAssocModal
      .locator('[data-testid="biz-association-prints-table"]')
      .innerText();
    check(
      printTableText.includes('E2E 关联打印模板') && printTableText.includes('HTML'),
      'biz association modal shows print records',
      printTableText.slice(0, 120),
    );
    await payAssocModal.locator('.ant-modal-close').click();
    await page.waitForTimeout(300);
  } catch (error) {
    fail('payment UI scenario', error.message);
  }

  // 打印模板
  try {
    await page.goto(`${frontendUrl}/system/print`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="print-create"]').click();
    await page.locator('[data-testid="print-name"]').fill('E2E 打印模板');
    await page.locator('[data-testid="print-code"]').fill(`e2e_print_${Date.now()}`);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('新增成功'), 'print template created via UI');
    const printRow = page.locator('tbody tr', { hasText: 'E2E 打印模板' }).first();
    await printRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, printRow, '[data-testid="print-preview"]');
    await page.locator('[data-testid="print-frame"]').waitFor({ state: 'attached', timeout: 5000 });
    // 旧版模板变量由 HTML 占位符自动生成变量行，直接修改变量值后重新渲染，验证表单数据生效
    await page.locator('[data-testid="print-variables-key-1"]').waitFor({ state: 'visible', timeout: 5000 });
    check(
      (await page.locator('[data-testid="print-variables-key-1"]').inputValue()) === 'name',
      'print variables auto generated from placeholders',
    );
    await page.locator('[data-testid="print-variables-value-1"]').fill('李四');
    await page.locator('[data-testid="print-render"]').click();
    await page.waitForTimeout(800);
    const frameText = await page.frameLocator('[data-testid="print-frame"]').locator('body').innerText();
    check(frameText.includes('李四'), 'print template preview rendered edited variables via UI', frameText.slice(0, 80));
    check((await page.locator('[data-testid="print-do"]').count()) === 1, 'print pdf button visible');
    await page.locator('[data-testid="print-pdf"]').click();
    check(await waitToast('PDF 已生成'), 'print template server pdf exported via UI');
    await page.waitForTimeout(400);
    await page.keyboard.press('Escape');
    await page.waitForTimeout(400);

    // 可视化打印设计器：绑定菜单读取字段，添加信息区/明细列，实时预览并保存结构化模板
    await page.locator('[data-testid="print-create"]').click();
    await page.locator('[data-testid="print-name"]').fill('E2E 可视化打印');
    await page.locator('[data-testid="print-code"]').fill(`e2e_design_${Date.now()}`);
    await page.locator('[data-testid="print-mode"] label', { hasText: '可视化设计' }).click();
    await page.locator('[data-testid="print-designer"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="print-menu-select"]').click();
    await page.waitForTimeout(400);
    await page
      .locator('.ant-select-dropdown:visible .ant-select-item-option')
      .filter({ hasText: '用户管理' })
      .first()
      .click();
    await page.locator('[data-testid="print-field-list"]').waitFor({ state: 'visible', timeout: 6000 });
    const accountField = page.locator('[data-testid="print-field-list"] .field-item', { hasText: 'account' }).first();
    await accountField.locator('[data-testid="print-add-info"]').click();
    await accountField.locator('[data-testid="print-add-column"]').click();
    await page.waitForTimeout(1300);
    const designFrame = page.frameLocator('[data-testid="print-design-preview"]');
    const designPreviewText = await designFrame.locator('body').innerText();
    check(designPreviewText.includes('账号') || designPreviewText.includes('admin'), 'print designer live preview renders fields');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('新增成功'), 'structured print template created via UI');
    const designRow = page.locator('tbody tr', { hasText: 'E2E 可视化打印' }).first();
    await designRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, designRow, '[data-testid="print-preview"]');
    await page.locator('[data-testid="print-frame"]').waitFor({ state: 'attached', timeout: 5000 });
    await page.waitForTimeout(800);
    const structuredFrameText = await page.frameLocator('[data-testid="print-frame"]').locator('body').innerText();
    check(structuredFrameText.includes('账号') || structuredFrameText.includes('admin'), 'structured print template preview rendered');
    await page.locator('[data-testid="print-pdf"]').click();
    check(await waitToast('PDF 已生成'), 'structured print template pdf exported');
    await page.waitForTimeout(400);
    await page.keyboard.press('Escape');
    await page.waitForTimeout(400);
  } catch (error) {
    fail('print template UI scenario', error.message);
  }

  // 生态集成（MQTT / K3Cloud / ReZero 报表）
  try {
    await page.goto(`${frontendUrl}/system/ecosystem`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    check((await page.locator('[data-testid="ecosystem-page"]').innerText()).includes('MQTT'), 'ecosystem page rendered');
    check(
      (await page.locator('[data-testid="mqtt-payload"]').count()) === 0 &&
        (await page.locator('[data-testid="mqtt-message"]').count()) === 1 &&
        (await page.locator('[data-testid="k3-params"]').count()) === 1,
      'ecosystem mqtt and k3 use structured forms',
    );
    await page.locator('[data-testid="mqtt-message"]').fill('E2E MQTT 结构化消息');
    await page.locator('[data-testid="mqtt-extra-toggle"]').click();
    await page.locator('[data-testid="mqtt-extra-panel"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.locator('[data-testid="mqtt-extra-add"]').click();
    await page.locator('[data-testid="mqtt-extra-key-0"]').fill('source');
    await page.locator('[data-testid="mqtt-extra-value-0"]').fill('e2e');
    await page.locator('[data-testid="mqtt-publish"]').click();
    await page.locator('[data-testid="mqtt-result"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="mqtt-result"]').innerText()).includes('Log'), 'mqtt publish via UI');
    await page.locator('[data-testid="k3-test"]').click();
    await page.locator('[data-testid="k3-result"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="k3-result"]').innerText()).includes('Mock'), 'k3cloud test via UI');
    await page.locator('[data-testid="k3-params-add"]').click();
    await page.locator('[data-testid="k3-params-key-1"]').fill('Number');
    await page.locator('[data-testid="k3-params-value-1"]').fill('E2E-001');
    await page.locator('[data-testid="k3-execute"]').click();
    await page.waitForTimeout(600);
    check((await page.locator('[data-testid="k3-result"]').innerText()).includes('模拟执行成功'), 'k3cloud execute via UI');
    await page.locator('[data-testid="report-load"]').click();
    await page.waitForTimeout(700);
    await page.locator('[data-testid="report-render"]').click();
    await page.locator('[data-testid="report-table"]').waitFor({ state: 'visible', timeout: 5000 });
    check((await page.locator('[data-testid="report-table"]').innerText()).includes('账号'), 'rezero report rendered via UI');
  } catch (error) {
    fail('ecosystem UI scenario', error.message);
  }

  // 数据库视图
  try {
    await page.goto(`${frontendUrl}/system/db-view`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="dbview-create"]').click();
    await page.locator('[data-testid="dbview-name"]').fill('E2E 用户视图');
    await page.locator('[data-testid="dbview-code"]').fill(`e2e_view_${Date.now()}`);
    await page.locator('[data-testid="dbview-sql"]').fill('SELECT id, account, name FROM sys_user WHERE is_deleted = 0');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('新增成功'), 'database view created via UI');
    const dbViewRow = page.locator('tbody tr', { hasText: 'E2E 用户视图' }).first();
    await dbViewRow.waitFor({ state: 'visible', timeout: 8000 });
    await clickRowAction(page, dbViewRow, '[data-testid="dbview-preview-btn"]');
    await page.locator('[data-testid="dbview-preview-table"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    check((await page.locator('[data-testid="dbview-preview-table"]').innerText()).includes('account'), 'database view preview via UI');
    await page.keyboard.press('Escape');
    await page.waitForTimeout(400);
    await clickRowAction(page, dbViewRow, /删除/);
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').click();
    check(await waitToast('删除成功'), 'database view deleted via UI');
  } catch (error) {
    fail('database view UI scenario', error.message);
  }

  // 数据大屏
  try {
    await page.goto(`${frontendUrl}/screen`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    const screenText = await page.locator('[data-testid="screen-page"]').innerText();
    check(screenText.includes('LunarXanadu 数据大屏') && screenText.includes('用户总数'), 'screen page rendered');
    check((await page.locator('[data-testid="screen-chart"] canvas').count()) > 0, 'screen chart rendered');
  } catch (error) {
    fail('data screen UI scenario', error.message);
  }

  // 微信 Mock 登录：新账号未分配菜单权限时应退回登录页提示，且不能锁死后续 admin 登录
  try {
    // 微信登录场景使用独立 User-Agent，避免后续管理员登录撤销主测试浏览器会话
    const wxContext = await browser.newContext({ userAgent: 'LunarXanadu-E2E-WeChat/1.0' });
    const wxPage = await wxContext.newPage();
    await wxPage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
    await wxPage.waitForTimeout(800);
    await wxPage.locator('[data-testid="wechat-login"]').click();
    await wxPage.locator('[data-testid="login-no-menu-alert"]').waitFor({ state: 'visible', timeout: 8000 });
    check(
      wxPage.url().includes('/login') && wxPage.url().includes('no-menu'),
      'wechat mock login without menu returns to login with notice',
      wxPage.url(),
    );
    // 在同一个浏览器上下文中继续用管理员账号登录，验证微信登录后不会因残留令牌被锁在 404
    await wxPage.locator('input').nth(0).fill('admin');
    await wxPage.locator('input[type="password"]').fill('Admin@123456');
    await wxPage.locator('form button[type="submit"]').first().click();
    await wxPage.waitForURL('**/dashboard', { timeout: 15000 });
    const wxAfterAdminText = await wxPage.locator('body').innerText();
    check(
      wxAfterAdminText.includes('工作台') && wxAfterAdminText.includes('系统管理'),
      'admin login works after wechat login attempt',
    );
    await wxContext.close();
  } catch (error) {
    fail('wechat login UI scenario', error.message);
  }

  // 扫码登录：登录页二维码 + 已登录管理员确认 + 轮询登录
  try {
    // 扫码登录轮询端使用独立 User-Agent，模拟另一台扫码设备，避免撤销主测试浏览器会话
    const qrLoginContext = await browser.newContext({ userAgent: 'LunarXanadu-E2E-QR-Poll/1.0' });
    const qrLoginPage = await qrLoginContext.newPage();
    await qrLoginPage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
    await qrLoginPage.waitForTimeout(500);
    const [qrResp] = await Promise.all([
      qrLoginPage.waitForResponse((r) => r.url().includes('/api/auth/qr') && r.request().method() === 'POST'),
      qrLoginPage.locator('[data-testid="qr-login-open"]').click(),
    ]);
    const qrBody = await qrResp.json();
    const qrTicket = qrBody?.data?.ticket;
    await qrLoginPage.locator('[data-testid="qr-login-image"]').waitFor({ state: 'visible', timeout: 5000 });
    check(!!qrTicket, 'qr login modal shows qr image', qrTicket || '');
    const confirmResponse = await page.request.post(`${apiUrl}/api/auth/qr/${qrTicket}/confirm`, { headers: apiHeaders() });
    check(confirmResponse.ok(), 'qr login confirmed by logged-in user');
    await qrLoginPage.waitForURL('**/dashboard', { timeout: 12000 });
    check(!qrLoginPage.url().endsWith('/login'), 'qr login completes via polling', qrLoginPage.url());
    await qrLoginContext.close();
  } catch (error) {
    fail('qr login UI scenario', error.message);
  }

  // V5：开放平台 API Key
  try {
    await page.goto(`${frontendUrl}/system/api-key`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="apikey-create"]').click();
    await page.locator('[data-testid="apikey-name"]').fill('E2E API Key');
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('创建成功'), 'api key created via UI');
    await page.locator('[data-testid="apikey-secret-modal"]').waitFor({ state: 'visible', timeout: 5000 });
    const accessKeyText = await page.locator('[data-testid="apikey-access-key"]').innerText();
    check(accessKeyText.startsWith('ak_'), 'api key secret modal shows access key', accessKeyText);
    await page.locator('[data-testid="apikey-secret-close"]').click();
    await page.waitForTimeout(400);
    const apiKeyRow = page.locator('tbody tr', { hasText: 'E2E API Key' }).first();
    await apiKeyRow.waitFor({ state: 'visible', timeout: 5000 });
    check((await apiKeyRow.innerText()).includes('sk_****'), 'api key row shows masked secret');
  } catch (error) {
    fail('api key UI scenario', error.message);
  }

  // V5：插件市场与版本管理
  try {
    await page.goto(`${frontendUrl}/system/plugin-market`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    // vxe 固定右侧操作列在出现横向滚动时会同时渲染主表（被裁剪不可见）与固定列两份按钮节点，
    // 交互统一选择可见的固定列按钮，避免 Playwright 严格模式同时命中两个节点。
    await page.locator('[data-testid="market-install-approval-suite"]').filter({ visible: true }).click();
    check(await waitToast('安装成功'), 'plugin installed via UI');
    await page.waitForTimeout(700);
    await page.locator('[data-testid="market-upgrade-approval-suite"]').filter({ visible: true }).click();
    check(await waitToast('升级成功'), 'plugin upgraded via UI');
    await page.waitForTimeout(700);
    await page.locator('[data-testid="market-versions-approval-suite"]').filter({ visible: true }).click();
    await page.locator('[data-testid="market-versions-table"]').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(500);
    const versionText = await page.locator('[data-testid="market-versions-table"]').innerText();
    check(versionText.includes('1.2.0') && versionText.includes('1.0.0'), 'plugin version history rendered via UI');
    await page.keyboard.press('Escape');
    await page.waitForTimeout(500);
    await page.locator('[data-testid="market-uninstall-approval-suite"]').filter({ visible: true }).click();
    await page.locator('.ant-modal-confirm .ant-modal-confirm-btns .ant-btn-dangerous').click();
    check(await waitToast('卸载成功'), 'plugin uninstalled via UI');
  } catch (error) {
    fail('plugin market UI scenario', error.message);
  }

  // V5：移动端响应式布局
  try {
    // 移动端场景使用独立 User-Agent，避免与桌面主测试浏览器互相撤销同账号会话
    const mobileContext = await browser.newContext({ viewport: { width: 390, height: 844 }, userAgent: 'LunarXanadu-E2E-Mobile/1.0' });
    const mobilePage = await mobileContext.newPage();
    await mobilePage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
    await mobilePage.locator('input').nth(0).fill('admin');
    await mobilePage.locator('input[type="password"]').fill('Admin@123456');
    await mobilePage.locator('form button[type="submit"]').first().click();
    await mobilePage.waitForURL('**/dashboard', { timeout: 15000 });
    await mobilePage.waitForTimeout(1000);
    const mobileText = await mobilePage.locator('body').innerText();
    check(mobileText.includes('用户总数'), 'mobile dashboard rendered');
    check((await mobilePage.locator('.ant-layout-sider').filter({ visible: true }).count()) === 0, 'mobile sider hidden for drawer navigation');
    check((await mobilePage.locator('[data-testid="layout-nav-trigger"]').filter({ visible: true }).count()) > 0, 'mobile nav trigger visible');
    const mobileDashboardOverflow = await mobilePage.evaluate(() => {
      const content = document.querySelector('.content');
      return document.documentElement.scrollWidth <= window.innerWidth + 1 && (content?.scrollWidth || 0) <= (content?.clientWidth || 0) + 1;
    });
    check(mobileDashboardOverflow, 'mobile dashboard has no horizontal overflow');
    await mobilePage.locator('[data-testid="layout-nav-trigger"]').click();
    await mobilePage.waitForTimeout(450);
    check((await mobilePage.locator('[data-testid="mobile-nav-content"]').filter({ visible: true }).count()) > 0, 'mobile drawer menu opens');
    await mobilePage.locator('.mobile-nav-close').click();
    // 抽屉关闭有收起动画，等待内容节点全部不可见后再断言，避免固定等待时间在负载高时出现时序抖动
    await mobilePage
      .waitForFunction(
        () => {
          const nodes = [...document.querySelectorAll('[data-testid="mobile-nav-content"]')];
          return nodes.every((node) => {
            const rect = node.getBoundingClientRect();
            const style = getComputedStyle(node);
            return rect.width === 0 || rect.height === 0 || style.visibility === 'hidden' || style.display === 'none';
          });
        },
        null,
        { timeout: 5000 },
      )
      .catch(() => {});
    await mobilePage.waitForTimeout(150);
    check((await mobilePage.locator('[data-testid="mobile-nav-content"]').filter({ visible: true }).count()) === 0, 'mobile drawer menu closes');
    await mobileContext.close();
  } catch (error) {
    fail('mobile responsive UI scenario', error.message);
  }

  // V8：平台扩展页面
  try {
    await page.goto(`${frontendUrl}/system/extension`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const extText = await page.locator('[data-testid="extension-page"]').innerText();
    check(extText.includes('租户管理') && extText.includes('插件管理') && extText.includes('集成配置'), 'extension page tabs rendered');
    await page.locator('[data-testid="tenant-create"]').click();
    await page.locator('[data-testid="tenant-name"]').fill('E2E 租户');
    const e2eTenantCode = `e2e_tenant_${Date.now()}`;
    await page.locator('[data-testid="tenant-code"]').fill(e2eTenantCode);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    check(await waitToast('保存成功'), 'tenant created via UI');
    // 切换到新租户，验证超级管理员账号与超级管理员角色在每个租户均可见（仅查看）
    const tenantQueryRes = await page.request.get(
      `${apiUrl}/api/system/extensions/tenants?pageIndex=1&pageSize=20&keyword=${encodeURIComponent(e2eTenantCode)}`,
      { headers: apiHeaders() },
    );
    const tenantQueryBody = await tenantQueryRes.json();
    const e2eTenantId = (tenantQueryBody?.data?.items || []).find((item) => item.code === e2eTenantCode)?.id;
    check(!!e2eTenantId, 'created tenant id resolved for visibility check', JSON.stringify(tenantQueryBody).slice(0, 120));
    if (e2eTenantId) {
      await page.evaluate((id) => localStorage.setItem('lunarxanadu_tenant_id', String(id)), e2eTenantId);
      await page.goto(`${frontendUrl}/system/user`, { waitUntil: 'networkidle' });
      await page.waitForTimeout(800);
      const globalUserRow = page.locator('tbody tr', { hasText: 'admin' }).first();
      await globalUserRow.waitFor({ state: 'visible', timeout: 8000 });
      const globalUserText = await globalUserRow.innerText();
      const globalUserBodyText = await page.locator('body').innerText();
      check(
        globalUserText.includes('超级管理员') && globalUserBodyText.includes('全局超级管理员'),
        'tenant user list shows global super admin account',
        globalUserText.slice(0, 120),
      );
      await page.goto(`${frontendUrl}/system/role`, { waitUntil: 'networkidle' });
      await page.waitForTimeout(800);
      const globalRoleRow = page.locator('tbody tr', { hasText: 'super_admin' }).first();
      await globalRoleRow.waitFor({ state: 'visible', timeout: 8000 });
      const globalRoleText = await globalRoleRow.innerText();
      const globalRoleBodyText = await page.locator('body').innerText();
      check(
        globalRoleText.includes('超级管理员') && globalRoleBodyText.includes('全局超级管理员角色'),
        'tenant role list shows global super admin role',
        globalRoleText.slice(0, 120),
      );
      await page.evaluate(() => localStorage.removeItem('lunarxanadu_tenant_id'));
      await page.reload({ waitUntil: 'networkidle' });
      await page.waitForTimeout(400);
    }
  } catch (error) {
    fail('extension UI scenario', error.message);
  }

  // V9：补齐此前只做路由渲染检查的页面交互、表单校验、异常提示与上下游联动
  // 机构管理：接口异常提示、必填校验、新增根机构（选择租户）、用户页机构筛选树联动、编辑与删除全链路
  const e2eOrgStamp = Date.now();
  const e2eOrgCode = `e2e_org_${e2eOrgStamp}`;
  const e2eOrgName = `E2E机构${e2eOrgStamp}`;
  const e2eOrgEditedName = `${e2eOrgName}改`;
  let e2eOrgId = null;
  let e2eOrgTenantId = 1;
  try {
    // 接口故障注入：模拟机构树接口返回业务错误，页面保留主体并弹出错误提示，验证前端异常降解
    await page.route('**/api/system/orgs/tree*', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ code: 500, message: '模拟机构接口异常', data: null }),
      }),
    );
    await page.goto(`${frontendUrl}/system/org`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(700);
    const orgErrorToast = await page.locator('.ant-message').innerText().catch(() => '');
    const orgErrorPageRendered = (await page.locator('.page-card').count()) > 0;
    check(
      orgErrorToast.includes('模拟机构接口异常') && orgErrorPageRendered,
      'org page shows error toast and remains rendered on api failure',
      `toast=${orgErrorToast.slice(0, 80)} card=${orgErrorPageRendered}`,
    );
    await page.unroute('**/api/system/orgs/tree*');
  } catch (error) {
    await page.unroute('**/api/system/orgs/tree*').catch(() => {});
    fail('org api failure handling', error.message);
  }
  try {
    await page.goto(`${frontendUrl}/system/org`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await page.getByRole('button', { name: /新增机构/ }).filter({ visible: true }).click();
    await page.locator('.ant-modal:visible').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(300);
    // 空表单直接提交：应停留在弹窗并展示租户、名称、编码三项必填校验错误
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.waitForTimeout(400);
    const orgValidationErrors = await page.locator('.ant-modal:visible .ant-form-item-explain-error').allInnerTexts();
    check(
      orgValidationErrors.length >= 3 &&
        orgValidationErrors.some((text) => text.includes('所属租户')) &&
        orgValidationErrors.some((text) => text.includes('机构名称')) &&
        orgValidationErrors.some((text) => text.includes('机构编码')),
      'org create form validates required fields',
      JSON.stringify(orgValidationErrors),
    );
    await page.locator('[data-testid="org-tenant"]').click();
    await page.waitForTimeout(300);
    await page
      .locator('.ant-select-dropdown:not(.ant-select-dropdown-hidden) .ant-select-item-option', { hasText: '平台默认租户' })
      .first()
      .click();
    await page.locator('.ant-modal:visible input[placeholder="请输入机构名称"]').fill(e2eOrgName);
    await page.locator('.ant-modal:visible input[placeholder="例如 HQ"]').fill(e2eOrgCode);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    const orgCreateRow = page.locator('tbody tr').filter({ hasText: e2eOrgName }).filter({ visible: true }).first();
    await orgCreateRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    check((await orgCreateRow.count()) > 0, 'org created via UI and visible in tree');
    // 通过接口查询新机构主键与租户，供下方编辑/删除与失败清理定位
    const orgTreeRes = await page.request.get(`${apiUrl}/api/system/orgs/tree?allTenants=true`, { headers: apiHeaders() });
    const orgTreeBody = await orgTreeRes.json();
    const flattenOrgNodes = (nodes) =>
      (nodes || []).flatMap((node) => [node, ...flattenOrgNodes(node.children)]);
    const createdOrgNode = flattenOrgNodes(orgTreeBody?.data).find((node) => node.code === e2eOrgCode);
    e2eOrgId = createdOrgNode?.id || null;
    e2eOrgTenantId = createdOrgNode?.tenantId || 1;

    // 上下游联动：机构树新增后，用户管理页“所属机构”筛选树可立即选到新机构
    await page.goto(`${frontendUrl}/system/user`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    await page
      .locator('.toolbar .ant-select')
      .filter({ hasText: '所属机构' })
      .first()
      .click();
    await page.waitForTimeout(500);
    const userOrgTreeText = await page
      .locator('.ant-select-dropdown:not(.ant-select-dropdown-hidden)')
      .innerText()
      .catch(() => '');
    check(
      userOrgTreeText.includes(e2eOrgName),
      'new org appears in user page org filter tree',
      userOrgTreeText.slice(0, 120),
    );
    await page.keyboard.press('Escape');
    await page.waitForTimeout(300);

    // 编辑机构名称：保存后列表展示新名称
    await page.goto(`${frontendUrl}/system/org`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    const orgEditAnchor = page.locator('tbody tr').filter({ hasText: e2eOrgName }).filter({ visible: true }).first();
    await clickRowAction(page, orgEditAnchor, /编\s*辑/);
    await page.locator('.ant-modal:visible').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(300);
    await page.locator('.ant-modal:visible input[placeholder="请输入机构名称"]').fill(e2eOrgEditedName);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    const orgEditedRow = page.locator('tbody tr').filter({ hasText: e2eOrgEditedName }).filter({ visible: true }).first();
    await orgEditedRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
    check((await orgEditedRow.count()) > 0, 'org updated via UI and renamed in tree');

    // 删除机构：二次确认后行消失
    await clickRowAction(page, orgEditedRow, /删\s*除/);
    await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
    await page.waitForTimeout(800);
    const orgDeleted = (await page.locator('tbody tr').filter({ hasText: e2eOrgEditedName }).filter({ visible: true }).count()) === 0;
    check(orgDeleted && (await waitToast('删除成功')), 'org deleted via UI and removed from tree');
  } catch (error) {
    fail('org UI scenario', error.message);
  } finally {
    if (e2eOrgId) {
      await page.request
        .delete(`${apiUrl}/api/system/orgs/${e2eOrgId}`, {
          headers: { ...apiHeaders(), 'X-Tenant-Id': String(e2eOrgTenantId) },
        })
        .catch(() => {});
    }
  }

  // 字典管理：类型必填校验与新增、点击类型联动右侧字典数据、数据校验/新增/删除、删除类型级联清理
  const e2eDictStamp = Date.now();
  const e2eDictCode = `e2e_dict_${e2eDictStamp}`;
  const e2eDictName = `E2E字典${e2eDictStamp}`;
  const e2eDictLabel = `E2E选项${e2eDictStamp}`;
  let e2eDictTypeId = null;
  try {
    await page.goto(`${frontendUrl}/system/dict`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(900);
    const dictLeftCard = page.locator('.ant-card').nth(0);
    const dictRightCard = page.locator('.ant-card').nth(1);

    await dictLeftCard.getByRole('button', { name: /新增类型/ }).filter({ visible: true }).click();
    await page.locator('.ant-modal:visible').waitFor({ state: 'visible', timeout: 5000 });
    await page.waitForTimeout(300);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.waitForTimeout(400);
    const dictTypeErrors = await page.locator('.ant-modal:visible .ant-form-item-explain-error').allInnerTexts();
    check(
      dictTypeErrors.length >= 2 &&
        dictTypeErrors.some((text) => text.includes('字典名称')) &&
        dictTypeErrors.some((text) => text.includes('字典编码')),
      'dict type form validates required fields',
      JSON.stringify(dictTypeErrors),
    );
    await page.locator('.ant-modal:visible input[placeholder="例如 用户状态"]').fill(e2eDictName);
    await page.locator('.ant-modal:visible input[placeholder="例如 user_status"]').fill(e2eDictCode);
    await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
    await page.waitForTimeout(600);
    await dictLeftCard.locator('input[placeholder="名称 / 编码"]').fill(e2eDictCode);
    await dictLeftCard.getByRole('button', { name: /查\s*询/ }).click();
    await page.waitForTimeout(700);
    const dictTypeRow = dictLeftCard.locator('tbody tr').filter({ hasText: e2eDictCode }).filter({ visible: true }).first();
    await dictTypeRow.waitFor({ state: 'visible', timeout: 6000 }).catch(() => {});
    check((await dictTypeRow.count()) > 0, 'dict type created via UI and found by search');
    if ((await dictTypeRow.count()) > 0) {
      // 点击类型行联动右侧字典数据面板，标题应显示选中类型名称与编码
      await dictTypeRow.locator('td').first().click();
      await page.waitForTimeout(700);
      const dictRightTitle = await dictRightCard.locator('.ant-card-head-title').innerText();
      check(
        dictRightTitle.includes(e2eDictName) && dictRightTitle.includes(e2eDictCode),
        'selecting dict type loads its data panel',
        dictRightTitle.slice(0, 120),
      );
      // 查询类型主键供失败清理使用
      const dictTypeListRes = await page.request.get(
        `${apiUrl}/api/system/dicts/types?pageIndex=1&pageSize=20&keyword=${encodeURIComponent(e2eDictCode)}`,
        { headers: apiHeaders() },
      );
      const dictTypeListBody = await dictTypeListRes.json();
      e2eDictTypeId = (dictTypeListBody?.data?.items || []).find((item) => item.code === e2eDictCode)?.id || null;

      await dictRightCard.getByRole('button', { name: /新增数据/ }).filter({ visible: true }).click();
      await page.locator('.ant-modal:visible').waitFor({ state: 'visible', timeout: 5000 });
      await page.waitForTimeout(300);
      await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
      await page.waitForTimeout(400);
      const dictDataErrors = await page.locator('.ant-modal:visible .ant-form-item-explain-error').allInnerTexts();
      check(
        dictDataErrors.length >= 2 &&
          dictDataErrors.some((text) => text.includes('标签')) &&
          dictDataErrors.some((text) => text.includes('值')),
        'dict data form validates required fields',
        JSON.stringify(dictDataErrors),
      );
      await page.locator('.ant-modal:visible input[placeholder="展示名称"]').fill(e2eDictLabel);
      await page.locator('.ant-modal:visible input[placeholder="实际存储值"]').fill('1');
      await page.locator('.ant-modal:visible .ant-modal-footer .ant-btn-primary').click();
      const dictDataRow = dictRightCard.locator('tbody tr').filter({ hasText: e2eDictLabel }).filter({ visible: true }).first();
      await dictDataRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
      check((await dictDataRow.count()) > 0, 'dict data created and bound to selected type');
      if ((await dictDataRow.count()) > 0) {
        await clickRowAction(page, dictDataRow, /删\s*除/);
        await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
        await page.waitForTimeout(800);
        const dataGone =
          (await dictRightCard.locator('tbody tr').filter({ hasText: e2eDictLabel }).filter({ visible: true }).count()) === 0;
        check(dataGone, 'dict data deleted via UI');
      }
      const dictTypeRowAfter = dictLeftCard.locator('tbody tr').filter({ hasText: e2eDictCode }).filter({ visible: true }).first();
      if ((await dictTypeRowAfter.count()) > 0) {
        await clickRowAction(page, dictTypeRowAfter, /删\s*除/);
        await page.locator('.ant-modal-confirm .ant-btn-dangerous').click();
        await page.waitForTimeout(900);
      }
      const typeGone =
        (await dictLeftCard.locator('tbody tr').filter({ hasText: e2eDictCode }).filter({ visible: true }).count()) === 0;
      check(typeGone, 'dict type deleted via UI');
      e2eDictTypeId = null;
    } else {
      fail('dict data and type lifecycle', 'dict type row not found after creation');
    }
  } catch (error) {
    fail('dict UI scenario', error.message);
  } finally {
    if (e2eDictTypeId) {
      await page.request.delete(`${apiUrl}/api/system/dicts/types/${e2eDictTypeId}`, { headers: apiHeaders() }).catch(() => {});
    }
  }

  // 登录日志/操作日志：关键字查询、结果展示、CSV 导出下载，以及操作日志覆盖刚执行的字典/机构业务动作
  try {
    await page.goto(`${frontendUrl}/log/login`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(800);
    await page.locator('input[placeholder="账号 / 姓名 / IP"]').fill('admin');
    await page.getByRole('button', { name: /查\s*询/ }).filter({ visible: true }).click();
    await page.waitForTimeout(700);
    const loginLogTableText = await page.locator('.app-data-table').innerText();
    check(
      loginLogTableText.includes('admin') && loginLogTableText.includes('成功'),
      'login log query filters by keyword',
      loginLogTableText.slice(0, 120),
    );
    try {
      const [loginDownload] = await Promise.all([
        page.waitForEvent('download', { timeout: 8000 }),
        page.locator('[data-testid="login-log-export"]').filter({ visible: true }).click(),
      ]);
      const loginCsvName = loginDownload.suggestedFilename();
      check(/^login_logs_\d+\.csv$/.test(loginCsvName), 'login log export downloads csv', loginCsvName);
    } catch (error) {
      fail('login log export downloads csv', error.message);
    }

    await page.goto(`${frontendUrl}/log/operation`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(800);
    await page.locator('input[placeholder="账号 / 模块 / 动作 / 路径"]').fill('admin');
    await page.getByRole('button', { name: /查\s*询/ }).filter({ visible: true }).click();
    await page.waitForTimeout(900);
    const opLogTableText = await page.locator('.app-data-table').innerText();
    check(
      opLogTableText.includes('admin') && opLogTableText.includes('字典管理'),
      'operation log query shows recent business actions',
      opLogTableText.slice(0, 140),
    );
    try {
      const [opDownload] = await Promise.all([
        page.waitForEvent('download', { timeout: 8000 }),
        page.locator('[data-testid="operation-log-export"]').filter({ visible: true }).click(),
      ]);
      const opCsvName = opDownload.suggestedFilename();
      check(/^operation_logs_\d+\.csv$/.test(opCsvName), 'operation log export downloads csv', opCsvName);
    } catch (error) {
      fail('operation log export downloads csv', error.message);
    }
  } catch (error) {
    fail('log pages UI scenario', error.message);
  }

  // 企业通讯录：基于全量回归的本地钉钉/企业微信模拟服务验证加载、切换服务商、同步本地用户与用户管理列表联动
  try {
    const contactsStatusRes = await page.request.get(`${apiUrl}/api/system/contacts/status`, { headers: apiHeaders() });
    const contactsStatusBody = await contactsStatusRes.json();
    const contactsStatus = contactsStatusBody?.data || {};
    if (contactsStatus.dingTalkConfigured && contactsStatus.weComConfigured) {
      await page.goto(`${frontendUrl}/system/contacts`, { waitUntil: 'networkidle' });
      await page.waitForTimeout(700);
      await page.locator('[data-testid="contacts-load"]').filter({ visible: true }).click();
      await page.getByText('钉钉张三').first().waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
      const dingText = await page.locator('[data-testid="contacts-page"]').innerText();
      check(
        dingText.includes('研发部') && dingText.includes('钉钉张三'),
        'contacts page loads dingtalk departments and users',
        dingText.slice(0, 120),
      );

      await page.locator('label.ant-radio-button-wrapper', { hasText: '企业微信' }).first().click();
      await page.waitForTimeout(250);
      await page.locator('[data-testid="contacts-load"]').filter({ visible: true }).click();
      await page.getByText('企微李四').first().waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
      const wecomText = await page.locator('[data-testid="contacts-page"]').innerText();
      check(
        wecomText.includes('市场部') && wecomText.includes('企微李四'),
        'contacts page switches provider to wecom and loads users',
        wecomText.slice(0, 120),
      );

      await page.locator('[data-testid="contacts-sync"]').filter({ visible: true }).click();
      await page.locator('.ant-alert-success').waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
      const syncSummary = await page.locator('.ant-alert-success').innerText().catch(() => '');
      check(syncSummary.includes('同步完成'), 'contacts sync completes and shows summary', syncSummary.slice(0, 120));

      // 上下游联动：同步后的企业微信成员 wc_wc_u001 应出现在用户管理列表，可按账号搜索到
      await page.goto(`${frontendUrl}/system/user`, { waitUntil: 'networkidle' });
      await page.waitForTimeout(800);
      await page.locator('input[placeholder="账号 / 姓名 / 手机号 / 邮箱"]').fill('wc_wc_u001');
      await page.getByRole('button', { name: /查\s*询/ }).filter({ visible: true }).click();
      const syncedUserRow = page.locator('tbody tr', { hasText: '企微李四' }).filter({ visible: true }).first();
      await syncedUserRow.waitFor({ state: 'visible', timeout: 8000 }).catch(() => {});
      check((await syncedUserRow.count()) > 0, 'synced wecom user visible in user management');
    } else {
      check(false, 'contacts mock providers configured for UI test', JSON.stringify(contactsStatus));
    }
  } catch (error) {
    fail('contacts UI scenario', error.message);
  }

  // 关于项目：纯静态页面验证版本、许可证与能力分组内容完整渲染
  try {
    await page.goto(`${frontendUrl}/about`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(600);
    const aboutText = await page.locator('body').innerText();
    check(
      aboutText.includes('LunarXanadu 通用权限开发框架') && aboutText.includes('5.6.0') && aboutText.includes('MIT'),
      'about page shows version license and capability sections',
    );
  } catch (error) {
    fail('about page scenario', error.message);
  }

  // 验证码 UI 场景
  let captchaConfig = null;
  try {
    const headers = apiHeaders();
    const configResponse = await page.request.get(`${apiUrl}/api/system/configs?pageIndex=1&pageSize=50`, { headers });
    const configBody = await configResponse.json();
    captchaConfig = (configBody?.data?.items || []).find((item) => item.configKey === 'system.login.captcha.enabled');
    check(!!captchaConfig, 'captcha config found for UI test');

    if (captchaConfig) {
      await page.request.put(`${apiUrl}/api/system/configs/${captchaConfig.id}`, {
        headers,
        data: {
          name: captchaConfig.name,
          configKey: captchaConfig.configKey,
          configValue: 'true',
          groupName: captchaConfig.groupName,
          remark: captchaConfig.remark,
        },
      });

      // 验证码场景使用独立 User-Agent，保证各独立浏览器上下文的会话互不干扰
      const captchaContext = await browser.newContext({ userAgent: 'LunarXanadu-E2E-Captcha/1.0' });
      const captchaPage = await captchaContext.newPage();
      await captchaPage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
      await captchaPage
        .locator('img.captcha-image')
        .waitFor({ state: 'visible', timeout: 5000 })
        .catch(() => {});
      check((await captchaPage.locator('input[placeholder="请输入验证码"]').count()) === 1, 'captcha input visible when enabled');
      check((await captchaPage.locator('img.captcha-image').count()) === 1, 'captcha image visible when enabled');
      // 从 SVG 验证码图片解码字符并实际提交登录，验证验证码在获取请求与登录请求之间可被正确核销
      const captchaSrc = await captchaPage.locator('img.captcha-image').getAttribute('src');
      const captchaSvg = Buffer.from((captchaSrc || '').split(',')[1] || '', 'base64').toString('utf8');
      const captchaCode = Array.from(captchaSvg.matchAll(/<text[^>]*>([^<])<\/text>/g))
        .map((match) => match[1])
        .join('');
      await captchaPage.locator('input[type="password"]').fill('Admin@123456');
      await captchaPage.locator('input[placeholder="请输入验证码"]').fill(captchaCode);
      await captchaPage.locator('.login-card button[type="submit"]').click();
      await captchaPage
        .waitForURL((url) => !url.pathname.includes('/login'), { timeout: 8000 })
        .catch(() => {});
      const captchaLoginOk = await captchaPage.evaluate(() => !!localStorage.getItem('lunarxanadu_access_token'));
      check(captchaLoginOk, 'captcha login succeeds via UI', captchaCode);
      await captchaContext.close();
    }
  } catch (error) {
    fail('captcha UI scenario', error.message);
  } finally {
    if (adminToken && captchaConfig) {
      try {
        await page.request.put(`${apiUrl}/api/system/configs/${captchaConfig.id}`, {
          headers: { Authorization: `Bearer ${adminToken}` },
          data: {
            name: captchaConfig.name,
            configKey: captchaConfig.configKey,
            configValue: 'false',
            groupName: captchaConfig.groupName,
            remark: captchaConfig.remark,
          },
        });
      } catch {
        // 测试结束后忽略恢复配置失败，由全量回归脚本清理临时数据库。
      }
    }
  }

  check(errors.length === 0, 'no browser console or page errors', JSON.stringify(errors.slice(0, 5)));
  await browser.close();

  if (failed > 0) {
    console.error(`E2E regression failed: ${failed} failure(s)`);
    process.exit(1);
  }
  console.log('E2E regression passed.');
  process.exit(0);
})().catch((error) => {
  console.error(error);
  process.exit(1);
});
