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

  await page.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
  check((await page.title()).includes('LunarXanadu'), 'login page title');
  check((await page.locator('input[placeholder="请输入验证码"]').count()) === 0, 'captcha hidden by default');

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
  await page.getByRole('button', { name: /登\s*录/ }).click();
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
    dashboardText.includes('系统管理') &&
      dashboardText.includes('职位管理') &&
      dashboardText.includes('日志管理'),
    'dynamic sidebar menus rendered',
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
    ['/about', '关于项目'],
  ];

  for (const [route, title] of routes) {
    await page.goto(`${frontendUrl}${route}`, { waitUntil: 'networkidle' });
    await page.waitForTimeout(500);
    const text = await page.locator('body').innerText();
    check(text.includes(title) && !page.url().endsWith('/404'), `route ${route}`);
  }

  await page.goto(`${frontendUrl}/system/position`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  const positionText = await page.locator('body').innerText();
  check(positionText.includes('系统管理员') && positionText.includes('普通员工'), 'seed positions visible');

  await page.getByRole('button', { name: /新增职位/ }).click();
  await page.waitForTimeout(400);
  check((await page.locator('.ant-modal').count()) > 0, 'position create modal opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

  await page.goto(`${frontendUrl}/system/file`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  check((await page.getByRole('button', { name: /上传文件/ }).count()) > 0, 'file upload button visible');

  await page.goto(`${frontendUrl}/system/user`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  check(
    (await page.locator('[data-testid="user-export"]').count()) === 1 &&
      (await page.locator('[data-testid="user-import"]').count()) === 1,
    'user export/import buttons visible',
  );
  await page.getByRole('button', { name: /新增用户/ }).click();
  await page.waitForTimeout(500);
  const userModalText = await page.locator('.ant-modal').first().innerText();
  check(userModalText.includes('职位') && userModalText.includes('角色'), 'user modal contains role and position fields');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

  await page.goto(`${frontendUrl}/system/role`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(500);
  await page.getByRole('button', { name: /分配菜单/ }).first().click();
  await page.waitForTimeout(900);
  check((await page.locator('.ant-modal .ant-tree').count()) > 0, 'role assign menu tree opens');
  await page.keyboard.press('Escape');
  await page.waitForTimeout(400);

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
  await page.locator('[data-testid="theme-toggle"]').click();
  await page.waitForTimeout(400);
  const darkMode = await page.evaluate(() => document.documentElement.dataset.theme);
  const darkBg = await page.evaluate(() => getComputedStyle(document.body).backgroundColor);
  check(darkMode === 'dark' && darkBg !== lightBg, 'dark mode toggle applies dark theme', `${lightBg} -> ${darkBg}`);

  await page.locator('[data-testid="theme-settings"]').click();
  await page.waitForTimeout(350);
  check((await page.locator('[data-testid="theme-panel"]').count()) === 1, 'theme settings panel opens');
  await page.locator('[data-testid="theme-color-52c41a"]').click();
  await page.waitForTimeout(250);
  const primaryColor = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-primary'));
  check(primaryColor === '#52c41a', 'theme color preset applies', primaryColor);
  await page.locator('[data-testid="theme-reset"]').click();
  await page.waitForTimeout(300);
  const resetMode = await page.evaluate(() => document.documentElement.dataset.theme);
  const resetColor = await page.evaluate(() => document.documentElement.style.getPropertyValue('--lx-primary'));
  check(resetMode === 'light' && resetColor === '#1677ff', 'theme reset restores defaults', `${resetMode}/${resetColor}`);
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

  let adminToken = null;
  let captchaConfig = null;
  try {
    const loginResponse = await page.request.post(`${apiUrl}/api/auth/login`, {
      data: { account: 'admin', password: 'Admin@123456' },
    });
    const loginBody = await loginResponse.json();
    adminToken = loginBody?.data?.accessToken || null;
    const headers = { Authorization: `Bearer ${adminToken}` };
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

      const captchaContext = await browser.newContext();
      const captchaPage = await captchaContext.newPage();
      await captchaPage.goto(`${frontendUrl}/login`, { waitUntil: 'networkidle' });
      await captchaPage
        .locator('img.captcha-image')
        .waitFor({ state: 'visible', timeout: 5000 })
        .catch(() => {});
      check((await captchaPage.locator('input[placeholder="请输入验证码"]').count()) === 1, 'captcha input visible when enabled');
      check((await captchaPage.locator('img.captcha-image').count()) === 1, 'captcha image visible when enabled');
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
