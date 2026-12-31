/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/markdown.js
 * 模块职责：提供轻量、安全的 Markdown 转 HTML 渲染工具，供文件管理页预览 .md 文件使用，避免引入额外第三方依赖。
 * 主要功能：先对原文做 HTML 转义，再解析标题、段落、加粗/斜体/删除线、行内代码、代码块、引用、有序/无序列表、
 *           分隔线与安全链接；链接仅允许 http/https/mailto/站内相对地址与锚点，禁止 javascript: 等危险协议。
 */

// 将文本中的 HTML 特殊字符转义，是防止 Markdown 内容注入脚本/标签的第一道安全边界。
function escapeHtml(text) {
  return String(text || '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

// 校验 Markdown 链接地址协议：仅允许 http(s)、mailto、以 / 开头的站内路径或 # 锚点，其他协议返回空字符串。
function sanitizeUrl(rawUrl) {
  const url = String(rawUrl || '').trim();
  if (!url) return '';
  if (/^(https?:\/\/|mailto:)/i.test(url) || /^(\/|#)/.test(url)) {
    return escapeHtml(url);
  }
  return '';
}

/**
 * 将 Markdown 文本渲染为安全 HTML 片段：原文先进行 HTML 转义，代码块与行内代码临时占位避免被再次格式化，
 * 最后恢复代码占位并返回可直接挂载到 v-html 的 HTML 字符串。
 * @param {string} markdown 原始 Markdown 文本
 * @returns {string} 转义并渲染后的 HTML 字符串
 */
export function renderMarkdown(markdown) {
  const source = String(markdown || '').replace(/\r\n?/g, '\n');
  if (!source.trim()) return '';

  const escaped = escapeHtml(source);
  const codeBlocks = [];
  const inlineCodes = [];

  // 先提取围栏代码块（```lang ... ```），避免其中的 Markdown 符号被当作正文格式解析。
  let working = escaped.replace(/```([^\n`]*)\n([\s\S]*?)```/g, (_match, _lang, code) => {
    const index = codeBlocks.length;
    codeBlocks.push(`<pre class="md-code-block"><code>${code.replace(/\n$/, '')}</code></pre>`);
    return `\n\u0000CODEBLOCK${index}\u0000\n`;
  });

  /**
   * 渲染单行内联 Markdown：行内代码、链接、加粗、斜体与删除线；所有输入已完成 HTML 转义。
   * @param {string} line 已转义的 Markdown 行
   * @returns {string} 内联 HTML 片段
   */
  function renderInline(line) {
    let out = line;
    // 行内代码优先占位，避免反引号内内容被加粗/链接规则误处理。
    out = out.replace(/`([^`]+)`/g, (_match, code) => {
      const index = inlineCodes.length;
      inlineCodes.push(`<code>${code}</code>`);
      return `\u0000INLINECODE${index}\u0000`;
    });
    out = out.replace(/!\[([^\]]*)\]\(([^)\s]+)\)/g, (match, alt, url) => {
      const safe = sanitizeUrl(url);
      return safe ? `<img class="md-image" src="${safe}" alt="${alt}" />` : match;
    });
    out = out.replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (match, label, url) => {
      const safe = sanitizeUrl(url);
      if (!safe) return match;
      return `<a href="${safe}" target="_blank" rel="noopener noreferrer">${label}</a>`;
    });
    out = out.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
    out = out.replace(/__([^_]+)__/g, '<strong>$1</strong>');
    out = out.replace(/(^|[^*])\*([^*\n]+)\*/g, '$1<em>$2</em>');
    out = out.replace(/~~([^~]+)~~/g, '<del>$1</del>');
    return out;
  }

  // 按行解析块级结构：标题、引用、列表、分隔线与普通段落。
  const htmlParts = [];
  let paragraphLines = [];
  let listType = '';
  let quoteLines = [];

  const flushParagraph = () => {
    if (paragraphLines.length === 0) return;
    htmlParts.push(`<p>${paragraphLines.map(renderInline).join('<br/>')}</p>`);
    paragraphLines = [];
  };
  const closeList = () => {
    if (!listType) return;
    htmlParts.push(`</${listType}>`);
    listType = '';
  };
  const flushQuote = () => {
    if (quoteLines.length === 0) return;
    htmlParts.push(`<blockquote>${quoteLines.map(renderInline).join('<br/>')}</blockquote>`);
    quoteLines = [];
  };

  for (const rawLine of working.split('\n')) {
    const line = rawLine.trimEnd();
    const trimmed = line.trim();

    const blockMatch = /^\u0000CODEBLOCK(\d+)\u0000$/.exec(trimmed);
    if (blockMatch) {
      flushParagraph();
      flushQuote();
      closeList();
      htmlParts.push(codeBlocks[Number(blockMatch[1])] || '');
      continue;
    }

    if (!trimmed) {
      flushParagraph();
      flushQuote();
      closeList();
      continue;
    }

    const headingMatch = /^(#{1,6})\s+(.*)$/.exec(trimmed);
    if (headingMatch) {
      flushParagraph();
      flushQuote();
      closeList();
      const level = headingMatch[1].length;
      htmlParts.push(`<h${level}>${renderInline(headingMatch[2])}</h${level}>`);
      continue;
    }

    if (/^(-{3,}|\*{3,}|_{3,})$/.test(trimmed)) {
      flushParagraph();
      flushQuote();
      closeList();
      htmlParts.push('<hr/>');
      continue;
    }

    const quoteMatch = /^>\s?(.*)$/.exec(trimmed);
    if (quoteMatch) {
      flushParagraph();
      closeList();
      quoteLines.push(quoteMatch[1]);
      continue;
    }

    const unorderedMatch = /^[-*+]\s+(.*)$/.exec(trimmed);
    if (unorderedMatch) {
      flushParagraph();
      flushQuote();
      if (listType !== 'ul') {
        closeList();
        listType = 'ul';
        htmlParts.push('<ul>');
      }
      htmlParts.push(`<li>${renderInline(unorderedMatch[1])}</li>`);
      continue;
    }

    const orderedMatch = /^\d+\.\s+(.*)$/.exec(trimmed);
    if (orderedMatch) {
      flushParagraph();
      flushQuote();
      if (listType !== 'ol') {
        closeList();
        listType = 'ol';
        htmlParts.push('<ol>');
      }
      htmlParts.push(`<li>${renderInline(orderedMatch[1])}</li>`);
      continue;
    }

    flushQuote();
    closeList();
    paragraphLines.push(trimmed);
  }

  flushParagraph();
  flushQuote();
  closeList();

  // 恢复行内代码与围栏代码块占位。
  let html = htmlParts.join('\n');
  html = html.replace(/\u0000INLINECODE(\d+)\u0000/g, (_match, index) => inlineCodes[Number(index)] || '');
  return html;
}
