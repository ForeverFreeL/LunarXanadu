#!/usr/bin/env node
/*
 * 代码注释质量审计工具（只检查，不自动生成或改写任何源码）：
 * 1. 扫描后端 C#、前端 Vue/JS 与移动端源码，定位缺失文件头注释或明显占位模板的注释；
 * 2. 禁止使用“批量生成模板”式的空泛注释，要求注释说明真实业务含义；
 * 3. 发现违规时输出文件/行号并返回非零退出码，供提交前自查使用。
 *
 * 用法：node scripts/check-code-comments.cjs
 */
const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..');
const issues = [];

const PLACEHOLDER_PATTERNS = [
  { re: /相关业务逻辑（/, desc: '占位式方法说明（相关业务逻辑）' },
  { re: /Web API 控制器（src\//, desc: '模板控制器注释（仅重复文件路径）' },
  { re: /类型定义（src\//, desc: '模板类型注释（仅重复文件路径）' },
  { re: /构造函数：初始化 [A-Za-z0-9_]+ 实例及其依赖/, desc: '模板构造函数注释' },
  { re: /\s属性：[A-Za-z0-9_\u4e00-\u9fff]*$/, desc: '模板属性注释（未说明业务用途）' },
  { re: /\s枚举成员：/, desc: '模板枚举成员注释' },
  { re: /方法说明：[A-Za-z0-9_]+\s*——\s*[A-Za-z0-9_]+\s*的业务\/交互处理/, desc: '模板前端方法注释' },
  { re: /功能概述：Vue 3 管理端页面、组件与接口封装/, desc: '模板前端文件头' },
  { re: /主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务\/接口\/基础设施逻辑/, desc: '模板文件头' },
  { re: /^\s*\/\/\/\s*[^\n]*（[A-Za-z_][A-Za-z0-9_]*\.[A-Za-z_][A-Za-z0-9_]*）\s*$/, desc: '仅翻译方法名的占位 XML 注释' },
];

function scanFile(file) {
  const rel = path.relative(root, file).replace(/\\/g, '/');
  const text = fs.readFileSync(file, 'utf8');
  const lines = text.split(/\r?\n/);
  const isCs = file.endsWith('.cs');
  const isVue = file.endsWith('.vue');
  const headerBlock = lines.slice(0, 30).join('\n');
  const hasCommentHeader = lines.slice(0, 30).some((line) => {
    const t = line.trim();
    if (!(t.startsWith('//') || t.startsWith('/*') || t.startsWith('*') || t.startsWith('<!--'))) return false;
    const cjk = (t.match(/[\u4e00-\u9fff]/g) || []).length;
    return cjk >= 6 || t.startsWith('/// <summary>') || /职责|文件说明|页面说明|组件说明|控制器说明/.test(t);
  });
  const hasClassOrPageSummary = /(?:^|\n)\s*(?:\/\/\/|\*|<!--).*[\u4e00-\u9fff]{6,}/.test(headerBlock);
  if (!hasCommentHeader && !hasClassOrPageSummary) {
    issues.push({ rel, line: 1, desc: '缺少文件头职责说明' });
  }
  lines.forEach((line, idx) => {
    for (const rule of PLACEHOLDER_PATTERNS) {
      if (rule.re.test(line)) {
        issues.push({ rel, line: idx + 1, desc: rule.desc, text: line.trim().slice(0, 100) });
        break;
      }
    }
  });
  if (isCs) {
    const genericMethods = lines.filter((line) => /^\s*\/\/\/\s*(执行|处理|获取|创建|更新|删除|保存|查询|加载)\s+[A-Za-z_][A-Za-z0-9_]*\s*相关业务逻辑/.test(line)).length;
    if (genericMethods > 0) {
      issues.push({ rel, line: 1, desc: `存在 ${genericMethods} 处占位式业务方法注释` });
    }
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

walk(path.join(root, 'src', 'backend'), (f) => f.endsWith('.cs'), scanFile);
walk(path.join(root, 'src', 'LunarXanadu.Frontend', 'src'), (f) => f.endsWith('.vue') || f.endsWith('.js'), scanFile);
walk(path.join(root, 'mobile'), (f) => f.endsWith('.vue') || f.endsWith('.js'), scanFile);

if (issues.length === 0) {
  console.log('[comments] OK: 未发现缺失职责说明或明显占位模板注释');
  process.exit(0);
}
const fileSet = new Map();
for (const item of issues) {
  if (!fileSet.has(item.rel)) fileSet.set(item.rel, []);
  fileSet.get(item.rel).push(item);
}
console.log(`[comments] 发现 ${issues.length} 处注释问题，涉及 ${fileSet.size} 个文件：`);
for (const [rel, list] of [...fileSet.entries()].sort()) {
  console.log(`- ${rel}（${list.length} 处）`);
  for (const item of list.slice(0, 5)) {
    console.log(`    L${item.line} ${item.desc}${item.text ? ' -> ' + item.text : ''}`);
  }
  if (list.length > 5) console.log(`    ... 其余 ${list.length - 5} 处`);
}
process.exit(1);
