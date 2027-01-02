#!/usr/bin/env node
/* Validate the uni-app mobile project structure without requiring HBuilderX. */
const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..', 'mobile');
let failed = 0;
function check(condition, name, detail = '') {
  if (condition) {
    console.log(`[PASS] ${name}`);
  } else {
    console.log(`[FAIL] ${name} ${detail}`);
    failed++;
  }
}
function read(relative) {
  return fs.readFileSync(path.join(root, relative), 'utf8');
}
function exists(relative) {
  return fs.existsSync(path.join(root, relative));
}

try {
  const requiredFiles = [
    'manifest.json',
    'pages.json',
    'App.vue',
    'main.js',
    'config.js',
    'common/auth.js',
    'common/request.js',
    'pages/login/index.vue',
    'pages/index/index.vue',
    'pages/notices/index.vue',
    'pages/profile/index.vue',
  ];
  for (const file of requiredFiles) {
    check(exists(file), `mobile file exists: ${file}`);
  }

  const pagesJson = JSON.parse(read('pages.json'));
  check(Array.isArray(pagesJson.pages) && pagesJson.pages.length >= 4, 'mobile pages.json declares pages');
  for (const page of pagesJson.pages) {
    check(exists(`${page.path}.vue`), `mobile page file exists: ${page.path}`);
  }

  const manifest = JSON.parse(read('manifest.json'));
  check(Boolean(manifest.name && manifest['vueVersion'] === '3'), 'mobile manifest uses Vue 3');

  const requestSource = read('common/request.js');
  check(requestSource.includes('Authorization') && requestSource.includes('X-Tenant-Id'), 'mobile request carries JWT and tenant header');
  check(requestSource.includes("'/pages/login/index'") || requestSource.includes('/pages/login/index'), 'mobile request redirects to login on 401');

  const loginSource = read('pages/login/index.vue');
  check(loginSource.includes('/api/auth/login') && loginSource.includes('X-Tenant-Id'), 'mobile login supports independent tenant header');
  check(read('pages/index/index.vue').includes('/api/dashboard/summary'), 'mobile home loads dashboard summary');
  check(read('pages/notices/index.vue').includes('/api/system/notices'), 'mobile notices page loads notices');
  check(read('pages/profile/index.vue').includes('/api/auth/profile'), 'mobile profile page loads profile');
  const mobileApprovalSource = read('pages/approvals/index.vue');
  check(
    mobileApprovalSource.includes('/api/approval/tasks/mine') &&
      mobileApprovalSource.includes('/api/approval/tasks/') &&
      mobileApprovalSource.includes('/api/approval/instances/mine'),
    'mobile approvals page loads todo and my instances',
  );
  check(
    mobileApprovalSource.includes('/api/approval/instances/') &&
      mobileApprovalSource.includes('/comments') &&
      mobileApprovalSource.includes('/urge') &&
      mobileApprovalSource.includes('/withdraw') &&
      mobileApprovalSource.includes('/resume') &&
      mobileApprovalSource.includes('/cancel'),
    'mobile approvals page supports detail comment urge and instance controls',
  );
  check(
    mobileApprovalSource.includes('审批详情') && mobileApprovalSource.includes('发表评论') && mobileApprovalSource.includes('已暂停'),
    'mobile approvals page renders detail panel comment editor and paused state',
  );
} catch (error) {
  console.log(`[FAIL] mobile check error: ${error.message}`);
  failed++;
}

if (failed > 0) {
  console.log(`Mobile project check failed: ${failed} failure(s).`);
  process.exit(1);
}
console.log('Mobile project check passed.');
