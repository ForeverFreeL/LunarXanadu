// ------------------------------------------------------------
// 文件说明：scripts/mobile-responsive.cjs
// 主要职责：后台管理系统手机端响应式回归测试。使用无头浏览器在 390x844 与 360x740 手机视口下登录系统，
//           检查登录页、布局壳（隐藏固定侧边栏并使用抽屉菜单）、全部业务页面无横向溢出、
//           多标签页切换、主要新增/编辑弹窗不超出视口、设计器弹窗手机端适配与扫码确认页宽度。
// 运行方式：node scripts/mobile-responsive.cjs --url http://127.0.0.1:5173 --api http://localhost:5080
// 退出码：0 表示全部断言通过；1 表示存在失败断言。
// ------------------------------------------------------------
const fs = require('fs');
const path = require('path');

const frontendDir = path.resolve(__dirname, '..', 'src', 'LunarXanadu.Frontend');
const { chromium } = require(path.join(frontendDir, 'node_modules', 'playwright-core'));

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
        ];
  return candidates.find((candidate) => candidate && fs.existsSync(candidate));
}

// 后台菜单包含的全部页面路由（与系统种子菜单保持一致），逐页检查移动端无横向溢出。
const ROUTES = [
  '/dashboard', '/system/user', '/system/role', '/system/menu', '/system/org', '/system/position',
  '/system/dict', '/system/config', '/system/file', '/log/login', '/log/operation', '/system/codegen',
  '/system/notice', '/system/job', '/system/sensitive', '/system/email', '/system/email-template', '/system/sms',
  '/system/robot', '/system/form', '/system/pay', '/system/print', '/system/ecosystem', '/system/api-key',
  '/system/plugin-market', '/system/db-view', '/system/contacts', '/approval/flow', '/approval/instance',
  '/approval/doc-flow', '/approval/start', '/approval/mine', '/approval/todo', '/approval/done', '/approval/cc',
  '/system/doc',
  '/screen', '/system/ip-location', '/system/extension', '/message', '/monitor/online',
  '/monitor/server', '/monitor/task', '/monitor/backup', '/monitor/event', '/tools', '/log/archive', '/about',
];

// 需要点击“新增/编辑”检查弹窗适配的页面；其中在线表单、流程设计器与打印模板验证设计器手机端专项样式。
const MODAL_CASES = [
  { route: '/system/user' },
  { route: '/system/role' },
  { route: '/system/menu' },
  { route: '/system/org' },
  { route: '/system/dict' },
  { route: '/system/config' },
  { route: '/system/notice' },
  { route: '/system/job' },
  { route: '/system/email-template' },
  { route: '/system/extension' },
  { route: '/system/api-key' },
  { route: '/system/ip-location' },
  { route: '/approval/doc-flow' },
  { route: '/monitor/task' },
  { route: '/system/form', designer: 'form' },
  { route: '/approval/flow', designer: 'flow' },
  { route: '/system/print', designer: 'print', afterOpen: async (page) => {
    const radio = page.locator('label.ant-radio-button-wrapper', { hasText: '可视化设计' }).filter({ visible: true }).first();
    if (await radio.count() > 0) {
      await radio.click();
      await page.waitForTimeout(600);
    }
  } },
];

let passCount = 0;
let failCount = 0;
const failures = [];
function check(condition, name, detail = '') {
  if (condition) {
    passCount += 1;
    console.log(`[PASS] ${name}`);
  } else {
    failCount += 1;
    failures.push(name + (detail ? ` :: ${detail}` : ''));
    console.log(`[FAIL] ${name}${detail ? ' ' + detail : ''}`);
  }
}

/**
 * 登录后台管理界面，使用真实表单输入提交并等待进入仪表盘。
 * @param {import('playwright-core').Page} page 页面对象
 */
async function loginAdmin(page) {
  await page.goto(`${frontendUrl}/login`, { waitUntil: 'domcontentloaded', timeout: 20000 });
  await page.waitForTimeout(600);
  await page.locator('input').nth(0).fill('admin');
  await page.locator('input[type="password"]').first().fill('Admin@123456');
  await page.locator('form button[type="submit"]').first().click();
  await page.waitForURL('**/dashboard', { timeout: 20000 });
  await page.waitForTimeout(700);
}

/**
 * 采集当前页面宽度溢出情况：文档整体宽度、内容区宽度以及非滚动容器内的越界元素。
 * 会排除 vxe-table 内部固定列/横向滚动层、ant-switch 内部拖动节点与 vue-flow 画布节点等正常滚动画布元素。
 * @param {import('playwright-core').Page} page 页面对象
 */
async function collectOverflow(page) {
  return page.evaluate(() => {
    const vw = window.innerWidth;
    const content = document.querySelector('.content');
    const result = {
      vw,
      docSW: document.documentElement.scrollWidth,
      contentSW: content ? content.scrollWidth : 0,
      contentCW: content ? content.clientWidth : 0,
      offenders: [],
      maxActionColumnWidth: 0,
    };
    if (!content) return result;
    // 统计当前页表格操作列单元格宽度：手机端应统一下降到紧凑宽度（108px 上限），避免固定操作列占据大半屏幕。
    for (const cell of content.querySelectorAll('.lx-action-cell')) {
      const td = cell.closest('td');
      if (td) {
        result.maxActionColumnWidth = Math.max(result.maxActionColumnWidth, Math.round(td.getBoundingClientRect().width));
      }
    }
    const inAllowedScroller = (el) => {
      if (el.closest('.vxe-table--header-wrapper, .vxe-table--body-wrapper, .vxe-table--footer-wrapper, .vxe-table--fixed-left-wrapper, .vxe-table--fixed-right-wrapper, .vxe-table--header-inner-wrapper, .vxe-table--body-inner-wrapper, .ant-switch, .vue-flow, .ant-select-dropdown')) {
        return true;
      }
      let parent = el.parentElement;
      while (parent && parent !== content) {
        const style = getComputedStyle(parent);
        if ((style.overflowX === 'auto' || style.overflowX === 'scroll') && parent.scrollWidth > parent.clientWidth + 1) return true;
        parent = parent.parentElement;
      }
      return false;
    };
    const seen = new Set();
    for (const el of content.querySelectorAll('*')) {
      const rect = el.getBoundingClientRect();
      if (rect.width === 0 || rect.height === 0) continue;
      const style = getComputedStyle(el);
      if (style.position === 'fixed' || style.visibility === 'hidden' || style.display === 'none') continue;
      if (rect.right > vw + 1 || rect.left < -1) {
        if (inAllowedScroller(el)) continue;
        const cls = typeof el.className === 'string' ? el.className.split(/\s+/).filter(Boolean).slice(0, 4).join('.') : '';
        const key = el.tagName + (cls ? '.' + cls : '');
        if (!seen.has(key)) {
          seen.add(key);
          result.offenders.push({
            tag: el.tagName,
            cls: cls.slice(0, 80),
            left: Math.round(rect.left),
            right: Math.round(rect.right),
            width: Math.round(rect.width),
            text: (el.innerText || '').trim().slice(0, 24),
          });
        }
      }
    }
    result.offenders = result.offenders.slice(0, 8);
    return result;
  });
}

/**
 * 断言当前页面在手机视口下文档与内容区均无横向溢出。
 * @param {import('playwright-core').Page} page 页面对象
 * @param {string} label 断言名称
 */
async function assertNoPageOverflow(page, label) {
  const info = await collectOverflow(page);
  check(
    info.docSW <= info.vw + 1 && info.contentSW <= info.contentCW + 1 && info.offenders.length === 0,
    label,
    JSON.stringify(info).slice(0, 500),
  );
}

/**
 * 判断当前打开的 Ant Design 弹窗是否完整位于手机视口内，并返回弹窗与内部设计器自适应信息。
 * @param {import('playwright-core').Page} page 页面对象
 */
async function collectModalInfo(page) {
  return page.evaluate(() => {
    const wraps = [...document.querySelectorAll('.ant-modal-wrap')].filter(
      (wrap) => getComputedStyle(wrap).display !== 'none' && wrap.querySelector('.ant-modal-content'),
    );
    const wrap = wraps[wraps.length - 1];
    if (!wrap) return null;
    const content = wrap.querySelector('.ant-modal-content');
    const rect = content.getBoundingClientRect();
    const body = wrap.querySelector('.ant-modal-body');
    const footer = wrap.querySelector('.ant-modal-footer');
    const bodyStyle = body ? getComputedStyle(body) : null;
    const bodyScrollX = Boolean(body && bodyStyle && (bodyStyle.overflowX === 'auto' || bodyStyle.overflowX === 'scroll') && body.scrollWidth > body.clientWidth + 1);
    const footerRect = footer ? footer.getBoundingClientRect() : null;
    const designerBody = wrap.querySelector('.designer-body');
    const designerCanvas = wrap.querySelector('.designer-canvas');
    const tip = wrap.querySelector('.mobile-designer-tip');
    return {
      title: (wrap.querySelector('.ant-modal-title')?.innerText || '').trim(),
      left: Math.round(rect.left),
      right: Math.round(rect.right),
      width: Math.round(rect.width),
      top: Math.round(rect.top),
      bottom: Math.round(rect.bottom),
      vw: window.innerWidth,
      vh: window.innerHeight,
      bodyScrollX,
      bodySW: body ? body.scrollWidth : 0,
      bodyCW: body ? body.clientWidth : 0,
      footerBottom: footerRect ? Math.round(footerRect.bottom) : null,
      tipVisible: !!(tip && tip.getBoundingClientRect().height > 0),
      designerColumns: designerBody ? getComputedStyle(designerBody).gridTemplateColumns : '',
      canvasHeight: designerCanvas ? Math.round(designerCanvas.getBoundingClientRect().height) : 0,
    };
  });
}

/**
 * 关闭当前打开的弹窗：优先按 ESC，仍显示时点击弹窗关闭按钮，确保弹窗状态不污染后续页面检查。
 * @param {import('playwright-core').Page} page 页面对象
 */
async function closeVisibleModal(page) {
  await page.keyboard.press('Escape').catch(() => {});
  await page.waitForTimeout(250);
  if ((await page.locator('.ant-modal-wrap').filter({ visible: true }).count()) > 0) {
    const closeBtn = page.locator('.ant-modal-wrap').filter({ visible: true }).last().locator('.ant-modal-close').first();
    if (await closeBtn.count() > 0) {
      await closeBtn.click({ timeout: 2000 }).catch(() => {});
      await page.waitForTimeout(250);
    }
  }
}

/**
 * 执行单个手机视口下的完整回归场景：登录页、布局抽屉、消息抽屉、全部页面、标签页与弹窗。
 * @param {import('playwright-core').Browser} browser 浏览器实例
 * @param {number} width 视口宽度
 * @param {number} height 视口高度
 * @param {{ checkModals: boolean, checkTabs: boolean, checkQrPage: boolean }} options 场景开关
 */
async function testViewport(browser, width, height, options) {
  const context = await browser.newContext({
    viewport: { width, height },
    isMobile: true,
    hasTouch: true,
    deviceScaleFactor: 2,
    userAgent: `LunarXanadu-Mobile-${width}/1.0`,
  });
  const page = await context.newPage();
  const runtimeErrors = [];
  page.on('pageerror', (error) => runtimeErrors.push('pageerror:' + error.message));
  page.on('console', (message) => {
    if (message.type() === 'error') runtimeErrors.push('console:' + message.text());
  });
  const prefix = `[${width}x${height}]`;

  try {
    // ---------- 登录页 ----------
    await page.goto(`${frontendUrl}/login`, { waitUntil: 'domcontentloaded', timeout: 20000 });
    await page.waitForTimeout(600);
    const loginInfo = await page.evaluate(() => {
      const card = document.querySelector('.login-card');
      const submit = document.querySelector('form button[type="submit"]');
      const rect = card ? card.getBoundingClientRect() : null;
      const submitRect = submit ? submit.getBoundingClientRect() : null;
      return {
        vw: window.innerWidth,
        docSW: document.documentElement.scrollWidth,
        card: rect ? { left: Math.round(rect.left), right: Math.round(rect.right), width: Math.round(rect.width) } : null,
        submitVisible: !!(submitRect && submitRect.height > 0),
      };
    });
    check(
      loginInfo.docSW <= loginInfo.vw + 1 && !!loginInfo.card && loginInfo.card.left >= -1 && loginInfo.card.right <= loginInfo.vw + 1 && loginInfo.submitVisible,
      `${prefix} 登录页无横向溢出且登录按钮可见`,
      JSON.stringify(loginInfo),
    );

    await loginAdmin(page);

    // ---------- 布局壳：手机端隐藏桌面侧栏，顶栏与内容区不溢出 ----------
    const layoutInfo = await page.evaluate(() => {
      const header = document.querySelector('.header');
      const content = document.querySelector('.content');
      const sider = document.querySelector('.ant-layout-sider');
      return {
        vw: window.innerWidth,
        docSW: document.documentElement.scrollWidth,
        headerWidth: header ? Math.round(header.getBoundingClientRect().width) : 0,
        headerSW: header ? header.scrollWidth : 0,
        contentWidth: content ? Math.round(content.getBoundingClientRect().width) : 0,
        contentSW: content ? content.scrollWidth : 0,
        contentCW: content ? content.clientWidth : 0,
        siderVisible: !!(sider && sider.getBoundingClientRect().width > 0 && getComputedStyle(sider).display !== 'none'),
        navTriggerVisible: !!document.querySelector('[data-testid="layout-nav-trigger"]'),
        messageBellVisible: !!document.querySelector('[data-testid="message-bell"]'),
        userTriggerVisible: !!document.querySelector('.user-trigger'),
        localeTriggerVisible: !!document.querySelector('[data-testid="locale-trigger"]'),
        themeTriggerVisible: !!document.querySelector('[data-testid="theme-settings"]'),
      };
    });
    check(
      !layoutInfo.siderVisible && layoutInfo.navTriggerVisible && layoutInfo.messageBellVisible && layoutInfo.userTriggerVisible && layoutInfo.localeTriggerVisible && layoutInfo.themeTriggerVisible,
      `${prefix} 手机端布局隐藏固定侧栏并保留顶栏导航/消息/用户入口`,
      JSON.stringify(layoutInfo),
    );
    check(
      layoutInfo.docSW <= layoutInfo.vw + 1 && layoutInfo.headerWidth <= layoutInfo.vw + 1 && layoutInfo.headerSW <= layoutInfo.headerWidth + 1 && layoutInfo.contentSW <= layoutInfo.contentCW + 1,
      `${prefix} 布局顶栏与内容区无横向溢出`,
      JSON.stringify(layoutInfo),
    );

    // ---------- 手机端抽屉菜单：打开、搜索菜单、点击跳转并自动关闭 ----------
    await page.locator('[data-testid="layout-nav-trigger"]').click();
    await page.waitForTimeout(500);
    const drawerInfo = await page.evaluate(() => {
      const content = document.querySelector('[data-testid="mobile-nav-content"]');
      const menu = document.querySelector('.mobile-sider-menu');
      const rect = content ? content.getBoundingClientRect() : null;
      return {
        exists: !!content,
        width: rect ? Math.round(rect.width) : 0,
        height: rect ? Math.round(rect.height) : 0,
        vh: window.innerHeight,
        vw: window.innerWidth,
        menuHeight: menu ? Math.round(menu.getBoundingClientRect().height) : 0,
        searchVisible: !!document.querySelector('[data-testid="mobile-menu-search-input"]'),
        tenantSwitchVisible: !!document.querySelector('[data-testid="mobile-tenant-switch"]'),
      };
    });
    check(
      drawerInfo.exists && drawerInfo.width > 0 && drawerInfo.width <= Math.min(300, Math.round(drawerInfo.vw * 0.86)) && drawerInfo.height >= drawerInfo.vh - 2 && drawerInfo.menuHeight > 60 && drawerInfo.searchVisible,
      `${prefix} 手机抽屉菜单正常打开并包含菜单树与菜单搜索`,
      JSON.stringify(drawerInfo),
    );
    check(drawerInfo.tenantSwitchVisible, `${prefix} 超级管理员手机抽屉底部显示租户切换器`, JSON.stringify(drawerInfo));

    await page.locator('[data-testid="mobile-menu-search-input"]').fill('用户');
    await page.waitForTimeout(300);
    const searchResultCount = await page.locator('[data-testid="mobile-menu-search-results"] button').count();
    check(searchResultCount > 0, `${prefix} 手机菜单搜索可检索到匹配菜单`, `count=${searchResultCount}`);
    const userResult = page.locator('[data-testid="mobile-menu-search-item-/system/user"]');
    if (await userResult.count() > 0) {
      await userResult.click();
      await page.waitForTimeout(750);
      const afterNav = await page.evaluate(() => ({
        path: location.pathname,
        drawerVisible: [...document.querySelectorAll('[data-testid="mobile-nav-content"]')].some((el) => el.getBoundingClientRect().width > 0 && getComputedStyle(el).visibility !== 'hidden'),
      }));
      check(afterNav.path === '/system/user' && !afterNav.drawerVisible, `${prefix} 点击手机菜单搜索结果跳转并自动关闭抽屉`, JSON.stringify(afterNav));
    } else {
      check(false, `${prefix} 点击手机菜单搜索结果跳转并自动关闭抽屉`, '未找到用户管理搜索结果');
    }

    // 重新打开抽屉并通过关闭按钮收起
    await page.goto(`${frontendUrl}/dashboard`, { waitUntil: 'domcontentloaded' });
    await page.waitForTimeout(600);
    await page.locator('[data-testid="layout-nav-trigger"]').click();
    await page.waitForTimeout(450);
    const closeBtn = page.locator('.mobile-nav-close');
    if (await closeBtn.count() > 0) {
      await closeBtn.first().click();
      await page.waitForTimeout(400);
    }
    const drawerClosed = await page.evaluate(() => ![...document.querySelectorAll('[data-testid="mobile-nav-content"]')].some((el) => el.getBoundingClientRect().width > 0 && getComputedStyle(el).visibility !== 'hidden'));
    check(drawerClosed, `${prefix} 点击关闭按钮可收起手机抽屉菜单`);

    // ---------- 消息抽屉宽度不超过视口 ----------
    await page.locator('[data-testid="message-bell"]').first().click();
    await page.waitForTimeout(700);
    const messageDrawer = await page.evaluate(() => {
      const wrap = document.querySelector('.message-drawer-root .ant-drawer-content-wrapper');
      return wrap ? { width: Math.round(wrap.getBoundingClientRect().width), vw: window.innerWidth } : null;
    });
    check(
      !!messageDrawer && messageDrawer.width > 0 && messageDrawer.width <= Math.ceil(messageDrawer.vw * 0.94),
      `${prefix} 消息抽屉宽度限制在手机屏幕内`,
      JSON.stringify(messageDrawer),
    );
    await page.keyboard.press('Escape');
    await page.waitForTimeout(350);

    // ---------- 全部菜单页面逐页无横向溢出、无控制台错误 ----------
    for (const route of ROUTES) {
      runtimeErrors.length = 0;
      await page.goto(`${frontendUrl}${route}`, { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(() => {});
      await page.waitForTimeout(650);
      const info = await collectOverflow(page);
      const errorText = runtimeErrors.slice(0, 2).join(' | ');
      const compactActions = info.maxActionColumnWidth === 0 || info.maxActionColumnWidth <= 120;
      check(
        info.docSW <= info.vw + 1 &&
          info.contentSW <= info.contentCW + 1 &&
          info.offenders.length === 0 &&
          compactActions &&
          runtimeErrors.length === 0,
        `${prefix} 页面 ${route} 手机端无横向溢出、操作列紧凑且无控制台错误`,
        `${JSON.stringify(info).slice(0, 420)}${errorText ? ' errors=' + errorText : ''}`,
      );
    }

    // ---------- 多标签页切换适配（仅主视口） ----------
    if (options.checkTabs) {
      for (const route of ['/system/extension', '/approval/instance']) {
        runtimeErrors.length = 0;
        await page.goto(`${frontendUrl}${route}`, { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(() => {});
        await page.waitForTimeout(700);
        const tabs = page.locator('.ant-tabs-tab').filter({ visible: true });
        const tabCount = await tabs.count();
        for (let i = 0; i < tabCount; i += 1) {
          const label = ((await tabs.nth(i).innerText().catch(() => '')) || '').trim().replace(/\s+/g, ' ');
          await tabs.nth(i).click({ timeout: 2000 }).catch(() => {});
          await page.waitForTimeout(550);
          const info = await page.evaluate(() => {
            const content = document.querySelector('.content');
            return {
              vw: window.innerWidth,
              docSW: document.documentElement.scrollWidth,
              cw: content ? content.clientWidth : 0,
              sw: content ? content.scrollWidth : 0,
            };
          });
          check(
            info.docSW <= info.vw + 1 && info.sw <= info.cw + 1 && runtimeErrors.length === 0,
            `${prefix} 标签页 ${route} - ${label || i + 1} 切换后无横向溢出`,
            `${JSON.stringify(info)} ${runtimeErrors.slice(0, 1).join(' | ')}`,
          );
          runtimeErrors.length = 0;
        }
      }
    }

    // ---------- 弹窗适配（仅主视口） ----------
    if (options.checkModals) {
      for (const modalCase of MODAL_CASES) {
        runtimeErrors.length = 0;
        await page.goto(`${frontendUrl}${modalCase.route}`, { waitUntil: 'domcontentloaded', timeout: 20000 }).catch(() => {});
        await page.waitForTimeout(700);
        let button = page.getByRole('button', { name: /新增|新建/ }).filter({ visible: true }).first();
        if (await button.count() === 0) {
          button = page.getByRole('button', { name: /编\s*辑/ }).filter({ visible: true }).first();
        }
        if (await button.count() === 0) {
          check(false, `${prefix} 弹窗 ${modalCase.route} 找到新增/编辑入口`, '未找到按钮');
          continue;
        }
        try {
          await button.click({ timeout: 2500 });
        } catch (error) {
          check(false, `${prefix} 弹窗 ${modalCase.route} 可点击打开`, String(error.message).slice(0, 160));
          continue;
        }
        await page.waitForTimeout(700);
        if (typeof modalCase.afterOpen === 'function') await modalCase.afterOpen(page);
        const modal = await collectModalInfo(page);
        if (!modal) {
          check(false, `${prefix} 弹窗 ${modalCase.route} 成功打开`, '未检测到可见弹窗');
          continue;
        }
        const fitsViewport = modal.left >= -1 && modal.right <= modal.vw + 1 && (modal.footerBottom === null || modal.footerBottom <= modal.vh + 1);
        check(fitsViewport, `${prefix} 弹窗 ${modalCase.route} 完整位于视口宽度与高度内`, JSON.stringify(modal));

        if (modalCase.designer === 'form') {
          check(modal.tipVisible && modal.bodyScrollX, `${prefix} 在线表单设计器弹窗显示手机端提示且画布可横向滑动查看`, JSON.stringify(modal));
        } else if (modalCase.designer === 'flow') {
          const singleColumn = modal.designerColumns.trim().split(/\s+/).length === 1;
          check(modal.tipVisible && singleColumn && modal.canvasHeight >= 400, `${prefix} 流程设计器弹窗手机端显示提示、三栏纵向堆叠且画布保持可操作高度`, JSON.stringify(modal));
        } else if (modalCase.designer === 'print') {
          const singleColumn = modal.designerColumns.trim().split(/\s+/).length === 1;
          check(!modal.bodyScrollX && singleColumn, `${prefix} 打印模板设计器弹窗手机端纵向堆叠且无横向溢出`, JSON.stringify(modal));
        } else {
          check(!modal.bodyScrollX, `${prefix} 弹窗 ${modalCase.route} 内容区无横向溢出`, JSON.stringify(modal));
        }
        check(runtimeErrors.length === 0, `${prefix} 弹窗 ${modalCase.route} 打开过程无控制台错误`, runtimeErrors.slice(0, 2).join(' | '));
        await closeVisibleModal(page);
      }
    }

    // ---------- 扫码确认页宽度（仅主视口） ----------
    if (options.checkQrPage) {
      try {
        const response = await fetch(`${apiUrl}/api/auth/qr`, { method: 'POST' });
        const payload = await response.json();
        const ticket = payload?.data?.ticket || '';
        if (ticket) {
          await page.goto(`${frontendUrl}/qr-confirm?ticket=${encodeURIComponent(ticket)}`, { waitUntil: 'domcontentloaded', timeout: 20000 });
          await page.waitForTimeout(600);
          const qrInfo = await page.evaluate(() => {
            const card = document.querySelector('.qr-card');
            const rect = card ? card.getBoundingClientRect() : null;
            return {
              vw: window.innerWidth,
              docSW: document.documentElement.scrollWidth,
              cardWidth: rect ? Math.round(rect.width) : 0,
              cardLeft: rect ? Math.round(rect.left) : 0,
              cardRight: rect ? Math.round(rect.right) : 0,
            };
          });
          check(
            qrInfo.docSW <= qrInfo.vw + 1 && qrInfo.cardWidth > 0 && qrInfo.cardLeft >= -1 && qrInfo.cardRight <= qrInfo.vw + 1,
            `${prefix} 扫码登录确认页卡片宽度适配手机屏幕`,
            JSON.stringify(qrInfo),
          );
        } else {
          check(false, `${prefix} 扫码登录确认页卡片宽度适配手机屏幕`, '创建二维码票据失败');
        }
      } catch (error) {
        check(false, `${prefix} 扫码登录确认页卡片宽度适配手机屏幕`, String(error.message).slice(0, 180));
      }
    }
  } finally {
    await context.close().catch(() => {});
  }
}

(async () => {
  const executablePath = detectBrowser();
  if (!executablePath) {
    console.error('未找到可用的 Edge/Chrome 浏览器，无法执行手机端响应式回归');
    process.exit(1);
  }
  const browser = await chromium.launch({ executablePath, headless: true, args: ['--no-sandbox'] });
  try {
    // 主手机视口：完整检查布局、全部页面、标签页、弹窗与扫码确认页
    await testViewport(browser, 390, 844, { checkModals: true, checkTabs: true, checkQrPage: true });
    // 小屏手机视口：验证更窄屏幕下全部页面与抽屉菜单仍无溢出
    await testViewport(browser, 360, 740, { checkModals: false, checkTabs: false, checkQrPage: false });
  } finally {
    await browser.close().catch(() => {});
  }
  console.log(`手机端响应式回归完成：通过 ${passCount} 项，失败 ${failCount} 项`);
  if (failCount > 0) {
    console.error('失败明细：');
    failures.slice(0, 30).forEach((item) => console.error('- ' + item));
    process.exit(1);
  }
  console.log('Mobile responsive regression passed.');
})().catch((error) => {
  console.error(error);
  process.exit(1);
});
