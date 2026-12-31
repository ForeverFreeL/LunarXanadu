/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/filePreview.js
 * 模块职责：集中维护文件管理页的允许上传类型、在线预览类型判定与 CSV 解析工具，
 *           让单文件上传、文件夹上传筛选与预览弹窗共享同一份扩展名口径，避免前端与服务端白名单不一致。
 * 主要功能：提供允许上传扩展名常量、图片 MIME 映射、预览类型解析 resolvePreviewKind、带行列上限的 parseCsv。
 */

// 允许上传的扩展名列表：与后端 FileStorageSettings.AllowedExtensions 默认白名单保持一致，用于上传 accept 与文件夹筛选。
export const ALLOWED_UPLOAD_EXTENSIONS = [
  '.jpg',
  '.jpeg',
  '.png',
  '.gif',
  '.webp',
  '.pdf',
  '.doc',
  '.docx',
  '.xls',
  '.xlsx',
  '.txt',
  '.csv',
  '.md',
  '.zip',
  '.rar',
];

// 上传组件 accept 属性值：直接由白名单拼接，确保选择文件与文件夹上传支持的格式完全一致。
export const UPLOAD_ACCEPT = ALLOWED_UPLOAD_EXTENSIONS.join(',');

// 图片扩展名到 MIME 的映射：用于把后端下载的 Blob 重建为正确类型，确保浏览器能直接渲染预览图。
export const IMAGE_MIME_MAP = {
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.png': 'image/png',
  '.gif': 'image/gif',
  '.webp': 'image/webp',
};

// 纯文本扩展名集合（txt 等）：按文本直接展示，避免浏览器把内容当作 HTML 执行。
export const TEXT_EXTENSIONS = new Set(['.txt', '.log', '.json', '.xml', '.yml', '.yaml', '.ini', '.conf', '.sql']);

// 需要服务端结构化解析的扩展名集合：Office 文档与压缩包统一调用 /api/system/files/{id}/preview 获取结构化内容。
export const STRUCTURED_EXTENSIONS = new Set(['.doc', '.docx', '.xls', '.xlsx', '.zip', '.rar']);

/**
 * 根据扩展名判定前端预览类型：图片、PDF、Markdown、CSV、纯文本或需要服务端解析的结构化文件。
 * @param {string} extension 小写文件扩展名（包含前导点）
 * @returns {'image'|'pdf'|'markdown'|'csv'|'text'|'structured'} 预览类型
 */
export function resolvePreviewKind(extension) {
  const ext = String(extension || '').toLowerCase();
  if (IMAGE_MIME_MAP[ext]) return 'image';
  if (ext === '.pdf') return 'pdf';
  if (ext === '.md') return 'markdown';
  if (ext === '.csv') return 'csv';
  if (STRUCTURED_EXTENSIONS.has(ext)) return 'structured';
  return 'text';
}

/**
 * 解析 CSV 文本为二维表格：支持双引号包裹字段、字段内逗号/换行与双引号转义，并限制最大行数与列数，
 * 超出上限时截断并返回 truncated=true，避免超大 CSV 渲染卡顿。
 * @param {string} text CSV 原始文本
 * @param {number} [maxRows=300] 最大返回行数
 * @param {number} [maxCols=50] 每行最大返回列数
 * @returns {{ rows: string[][], truncated: boolean }} 解析后的二维表格与截断标记
 */
export function parseCsv(text, maxRows = 300, maxCols = 50) {
  const source = String(text || '').replace(/^\uFEFF/, '');
  const rows = [];
  let row = [];
  let field = '';
  let inQuotes = false;
  let truncated = false;
  let index = 0;

  while (index < source.length) {
    const char = source[index];
    if (inQuotes) {
      if (char === '"') {
        // CSV 规范中使用连续两个双引号表示字段内的一个原始双引号
        if (source[index + 1] === '"') {
          field += '"';
          index += 2;
          continue;
        }
        inQuotes = false;
        index += 1;
        continue;
      }
      field += char;
      index += 1;
      continue;
    }

    if (char === '"') {
      inQuotes = true;
      index += 1;
      continue;
    }

    if (char === ',') {
      row.push(field);
      field = '';
      index += 1;
      continue;
    }

    if (char === '\r' || char === '\n') {
      if (char === '\r' && source[index + 1] === '\n') {
        index += 1;
      }
      row.push(field);
      field = '';
      rows.push(row);
      row = [];
      index += 1;
      if (rows.length >= maxRows) {
        // 还有剩余内容说明超过最大行数限制，标记截断
        truncated = source.slice(index).trim().length > 0;
        break;
      }
      continue;
    }

    field += char;
    index += 1;
  }

  // 文件末尾没有换行时补上最后一行内容
  if (!truncated && rows.length < maxRows && (field.length > 0 || row.length > 0)) {
    row.push(field);
    rows.push(row);
  }

  const limitedRows = rows.slice(0, maxRows).map((currentRow) => {
    if (currentRow.length > maxCols) {
      truncated = true;
      return currentRow.slice(0, maxCols);
    }
    return currentRow;
  });

  return { rows: limitedRows, truncated };
}
