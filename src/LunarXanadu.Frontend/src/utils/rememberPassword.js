/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/rememberPassword.js
 * 模块职责：登录页“记住密码”本地凭据的安全持久化工具。
 * 主要功能：
 * - 使用 Web Crypto AES-GCM 256 位加密账号密码后写入 localStorage，密文记录包含版本、随机 IV 与密文；
 * - 加密密钥为不可导出的 CryptoKey，保存在当前站点的 IndexedDB 中，不落盘为明文密钥，复制 localStorage 密文到其他站点无法解密；
 * - 提供保存、读取、清除能力；读取失败或数据损坏时自动清理，避免残留脏数据影响登录；
 * - 浏览器不支持 Web Crypto（非 HTTPS/非 localhost 等不安全上下文）或 IndexedDB 时明确返回不支持，不降级为明文存储。
 */

// localStorage 中保存加密凭据记录的键名，值为 { v, iv, data } JSON 字符串。
const STORAGE_KEY = 'lunarxanadu_remember_credentials';
// IndexedDB 数据库名称，用于持久化不可导出的 AES-GCM 密钥。
const DB_NAME = 'lunarxanadu_credentials';
// IndexedDB 数据库版本号，后续结构变更时递增。
const DB_VERSION = 1;
// IndexedDB 对象仓库名称，内部以固定键保存 CryptoKey。
const STORE_NAME = 'keys';
// 密钥在对象仓库中的主键名称，版本号变化时可生成新密钥并让旧密文自动失效。
const KEY_ID = 'remember_password_key_v1';
// 加密凭据记录版本，读取时校验以兼容将来格式变更。
const RECORD_VERSION = 1;

/**
 * 判断当前浏览器环境是否支持安全的记住密码能力。
 * 要求同时具备 Web Crypto SubtleCrypto（安全上下文）与 IndexedDB，否则不允许保存。
 * @returns {boolean} true 表示支持加密保存与读取
 */
export function isRememberPasswordSupported() {
  return (
    typeof window !== 'undefined' &&
    typeof window.indexedDB !== 'undefined' &&
    typeof window.crypto !== 'undefined' &&
    typeof window.crypto.subtle !== 'undefined'
  );
}

/**
 * 打开 IndexedDB 数据库并确保密钥对象仓库存在。
 * @returns {Promise<IDBDatabase>} 已打开的数据库连接，调用方负责关闭
 */
function openKeyDatabase() {
  return new Promise((resolve, reject) => {
    const request = window.indexedDB.open(DB_NAME, DB_VERSION);
    request.onupgradeneeded = () => {
      const db = request.result;
      if (!db.objectStoreNames.contains(STORE_NAME)) {
        db.createObjectStore(STORE_NAME);
      }
    };
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error || new Error('IndexedDB 打开失败'));
    request.onblocked = () => reject(new Error('IndexedDB 被其他页面占用'));
  });
}

/**
 * 从 IndexedDB 读取已保存的 AES-GCM 密钥。
 * @returns {Promise<CryptoKey|null>} 存在时返回不可导出的 CryptoKey，否则返回 null
 */
async function readStoredKey() {
  const db = await openKeyDatabase();
  try {
    return await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readonly');
      const request = tx.objectStore(STORE_NAME).get(KEY_ID);
      request.onsuccess = () => resolve(request.result || null);
      request.onerror = () => reject(request.error || new Error('读取密钥失败'));
    });
  } finally {
    db.close();
  }
}

/**
 * 读取或首次生成 AES-GCM 256 位密钥并写入 IndexedDB。
 * 生成的密钥设置 extractable=false，页面脚本无法导出原始字节，只能用于加解密。
 * @returns {Promise<CryptoKey>} 可用于 AES-GCM 加解密的密钥
 */
async function getOrCreateKey() {
  const existing = await readStoredKey();
  if (existing) {
    return existing;
  }
  const key = await window.crypto.subtle.generateKey(
    { name: 'AES-GCM', length: 256 },
    false,
    ['encrypt', 'decrypt'],
  );
  const db = await openKeyDatabase();
  try {
    await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).put(key, KEY_ID);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error || new Error('保存密钥失败'));
      tx.onabort = () => reject(tx.error || new Error('保存密钥事务中止'));
    });
  } finally {
    db.close();
  }
  return key;
}

/**
 * 将字节数组编码为 Base64 字符串（用于存储随机 IV 与密文）。
 * @param {Uint8Array} bytes 原始字节
 * @returns {string} Base64 字符串
 */
function bytesToBase64(bytes) {
  let binary = '';
  for (let index = 0; index < bytes.length; index += 1) {
    binary += String.fromCharCode(bytes[index]);
  }
  return window.btoa(binary);
}

/**
 * 将 Base64 字符串解码为字节数组。
 * @param {string} text Base64 字符串
 * @returns {Uint8Array} 解码后的字节
 */
function base64ToBytes(text) {
  const binary = window.atob(text);
  const bytes = new Uint8Array(binary.length);
  for (let index = 0; index < binary.length; index += 1) {
    bytes[index] = binary.charCodeAt(index);
  }
  return bytes;
}

/**
 * 保存记住密码凭据：用设备密钥加密账号与密码后写入 localStorage。
 * 不支持安全环境或存储失败时抛出异常，由登录页提示用户且不写入任何明文。
 * @param {string} account 登录账号
 * @param {string} password 登录密码
 * @returns {Promise<void>} 保存完成
 */
export async function saveRememberedCredentials(account, password) {
  if (!isRememberPasswordSupported()) {
    throw new Error('当前环境不支持安全的密码保存');
  }
  const normalizedAccount = String(account || '').trim();
  const rawPassword = String(password || '');
  if (!normalizedAccount || !rawPassword) {
    throw new Error('账号或密码为空');
  }
  const key = await getOrCreateKey();
  const iv = window.crypto.getRandomValues(new Uint8Array(12));
  const plaintext = new TextEncoder().encode(JSON.stringify({ account: normalizedAccount, password: rawPassword }));
  const cipherBuffer = await window.crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, plaintext);
  const record = {
    v: RECORD_VERSION,
    iv: bytesToBase64(iv),
    data: bytesToBase64(new Uint8Array(cipherBuffer)),
  };
  window.localStorage.setItem(STORAGE_KEY, JSON.stringify(record));
}

/**
 * 读取并解密已记住的账号密码。
 * 无记录返回 null；记录损坏、密钥缺失或解密失败时自动清除失效记录并返回 null。
 * @returns {Promise<{account: string, password: string}|null>} 解密后的凭据或 null
 */
export async function loadRememberedCredentials() {
  if (!isRememberPasswordSupported()) {
    return null;
  }
  let raw = null;
  try {
    raw = window.localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
  if (!raw) {
    return null;
  }
  try {
    const record = JSON.parse(raw);
    if (!record || record.v !== RECORD_VERSION || !record.iv || !record.data) {
      throw new Error('记录格式无效');
    }
    const key = await readStoredKey();
    if (!key) {
      throw new Error('设备密钥不存在');
    }
    const plainBuffer = await window.crypto.subtle.decrypt(
      { name: 'AES-GCM', iv: base64ToBytes(record.iv) },
      key,
      base64ToBytes(record.data),
    );
    const payload = JSON.parse(new TextDecoder().decode(plainBuffer));
    if (!payload?.account || typeof payload.password !== 'string' || !payload.password) {
      throw new Error('凭据内容无效');
    }
    return { account: String(payload.account), password: payload.password };
  } catch {
    clearRememberedCredentials();
    return null;
  }
}

/**
 * 清除本地保存的加密凭据记录，不删除 IndexedDB 中的设备密钥，便于下次重新保存时复用。
 */
export function clearRememberedCredentials() {
  try {
    window.localStorage.removeItem(STORAGE_KEY);
  } catch {
    // 隐私模式或存储受限时忽略清理异常。
  }
}
