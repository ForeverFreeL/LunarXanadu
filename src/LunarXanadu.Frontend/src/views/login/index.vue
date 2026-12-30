<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/login/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="login-page">
    <div class="login-tools">
      <a-button type="text" data-testid="login-locale" @click="toggleLocale">
        {{ localeStore.isEnglish ? '中文' : 'EN' }}
      </a-button>
      <a-button type="text" data-testid="login-theme-toggle" @click="themeStore.toggleMode()">
        <BulbFilled v-if="themeStore.isDark" />
        <BulbOutlined v-else />
      </a-button>
    </div>
    <div class="login-card">
      <div class="login-header">
        <div class="login-logo">L</div>
        <h1>LunarXanadu</h1>
        <p>{{ t('login.subtitle') }}</p>
      </div>
      <a-form :model="form" :rules="rules" layout="vertical" @finish="onSubmit">
        <a-form-item :label="t('login.account')" name="account">
          <a-input
            v-model:value="form.account"
            size="large"
            :placeholder="t('login.accountPlaceholder')"
            allow-clear
          >
            <template #prefix><UserOutlined /></template>
          </a-input>
        </a-form-item>
        <a-form-item :label="t('login.password')" name="password">
          <a-input-password v-model:value="form.password" size="large" :placeholder="t('login.passwordPlaceholder')">
            <template #prefix><LockOutlined /></template>
          </a-input-password>
        </a-form-item>
        <a-form-item :label="t('login.tenantIdLabel')" name="tenantId">
          <a-input
            v-model:value="form.tenantId"
            size="large"
            :placeholder="t('login.tenantIdPlaceholder')"
            allow-clear
            data-testid="login-tenant"
          />
        </a-form-item>
        <a-form-item v-if="captcha.enabled" :label="t('login.captcha')" name="captchaCode">
          <div class="captcha-row">
            <a-input
              v-model:value="form.captchaCode"
              size="large"
              :placeholder="t('login.captchaPlaceholder')"
              :maxlength="6"
              autocomplete="off"
            />
            <img
              :src="captcha.image"
              :alt="t('login.captchaAlt')"
              :title="t('login.captchaTitle')"
              class="captcha-image"
              @click="loadCaptcha"
            />
          </div>
        </a-form-item>
        <a-button type="primary" html-type="submit" size="large" block :loading="loading">
          {{ t('login.submit') }}
        </a-button>
      </a-form>
      <div v-if="oauthProviders.length" class="oauth-buttons">
        <a-button v-for="item in oauthProviders" :key="item.name" block @click="onOAuthLogin(item)">
          使用 {{ item.name }} 登录
        </a-button>
      </div>
      <div v-if="wechatConfig.enabled && wechatConfig.mode === 'Mock'" class="oauth-buttons">
        <a-button block data-testid="wechat-login" :loading="wechatLoading" @click="onWechatLogin">
          {{ t('login.wechatLogin') }}
        </a-button>
      </div>
      <div class="oauth-buttons">
        <a-button v-if="ldapConfig.enabled" block data-testid="ldap-login" :loading="ldapLoading" @click="onLdapLogin">
          LDAP / AD 登录
        </a-button>
        <a-button block data-testid="qr-login-open" @click="openQrLogin">扫码登录</a-button>
      </div>
      <div class="login-tip">{{ t('login.tip') }}</div>
    </div>
    <a-modal v-model:open="qrModal.open" title="扫码登录" :footer="null" width="320px" destroy-on-close @cancel="closeQrLogin">
      <div class="qr-box" data-testid="qr-login-modal">
        <img v-if="qrModal.image" :src="qrModal.image" alt="扫码登录二维码" class="qr-image" data-testid="qr-login-image" />
        <a-alert v-if="qrModal.status === 'expired'" type="warning" show-icon message="二维码已过期，请刷新" style="margin-bottom: 12px" />
        <div class="qr-tip">使用已登录的移动端或浏览器扫描二维码并确认登录</div>
        <a-button type="primary" block data-testid="qr-login-refresh" @click="startQrLogin">刷新二维码</a-button>
      </div>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, onUnmounted, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import QRCode from 'qrcode';
import { BulbFilled, BulbOutlined, LockOutlined, UserOutlined } from '@ant-design/icons-vue';
import { useUserStore } from '../../stores/user';
import { useThemeStore } from '../../stores/theme';
import { useLocaleStore } from '../../stores/locale';
import { createQrLogin, getCaptcha, getLdapConfig, getOAuthAuthorizeUrl, getOAuthProviders, getQrLoginStatus, getWechatConfig, ldapLogin, wechatLogin } from '../../api/auth';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const themeStore = useThemeStore();
const localeStore = useLocaleStore();
// 方法说明：t —— t 的业务/交互处理
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 响应式状态/监听：loading（加载状态）
const loading = ref(false);

// 响应式状态/监听：form（表单数据）
const form = reactive({
  account: 'admin',
  password: '',
  tenantId: '',
  captchaCode: '',
});

// 响应式状态/监听：captcha（验证码）
const captcha = reactive({
  enabled: false,
  id: '',
  image: '',
});

// 响应式状态/监听：rules（校验规则）
const rules = computed(() => ({
  account: [{ required: true, message: t('login.accountRequired'), trigger: 'blur' }],
  password: [{ required: true, message: t('login.passwordRequired'), trigger: 'blur' }],
  captchaCode: [
    {
      validator: (_, value) => {
        if (!captcha.enabled) {
          return Promise.resolve();
        }
        return value && value.trim()
          ? Promise.resolve()
          : Promise.reject(new Error(t('login.captchaRequired')));
      },
      trigger: 'blur',
    },
  ],
}));

// 方法说明：toggleLocale —— 切换 Locale
function toggleLocale() {
  localeStore.setLocale(localeStore.isEnglish ? 'zh-CN' : 'en-US');
}

// 方法说明：loadCaptcha —— 加载验证码
async function loadCaptcha() {
  try {
    const data = await getCaptcha();
    captcha.enabled = !!data?.enabled;
    captcha.id = data?.captchaId || '';
    captcha.image = data?.image || '';
    if (!captcha.enabled) {
      form.captchaCode = '';
    }
  } catch {
    captcha.enabled = false;
    captcha.id = '';
    captcha.image = '';
  }
}

// 方法说明：onSubmit —— 事件 Submit
async function onSubmit() {
  loading.value = true;
  try {
    const payload = {
      account: form.account.trim(),
      password: form.password,
      captchaId: captcha.enabled ? captcha.id : undefined,
      captchaCode: captcha.enabled ? form.captchaCode.trim() : undefined,
    };
    const data = await userStore.login(payload, form.tenantId.trim() || undefined);
    if (data?.passwordExpired) {
      localStorage.setItem('lunarxanadu_force_password_change', '1');
      message.warning('密码已过期，请及时修改密码');
    }
    message.success(t('login.success'));
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/';
    router.replace(redirect.startsWith('/') ? redirect : '/');
  } catch {
    // 登录失败后刷新验证码，错误提示已由 http 拦截器统一展示。
    form.captchaCode = '';
    await loadCaptcha();
  } finally {
    loading.value = false;
  }
}

// 响应式状态/监听：oauthProviders（OAuth 提供方）
const oauthProviders = ref([]);
// 方法说明：loadOAuthProviders —— 加载 OAuth 提供方
async function loadOAuthProviders() {
  try {
    const list = (await getOAuthProviders()) || [];
    oauthProviders.value = list.filter((item) => item.enabled);
  } catch {
    oauthProviders.value = [];
  }
}
// 方法说明：onOAuthLogin —— 事件 OAuth 登录
async function onOAuthLogin(item) {
  try {
    const data = await getOAuthAuthorizeUrl(item.name);
    if (data?.url) {
      window.location.href = data.url;
    }
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 响应式状态/监听：wechatConfig（微信配置）
const wechatConfig = reactive({ enabled: false, mode: 'Mock' });
// 响应式状态/监听：wechatLoading（微信加载状态）
const wechatLoading = ref(false);
// 方法说明：loadWechatConfig —— 加载微信配置
async function loadWechatConfig() {
  try {
    Object.assign(wechatConfig, (await getWechatConfig()) || {});
  } catch {
    wechatConfig.enabled = false;
  }
}
// 方法说明：onWechatLogin —— 事件微信登录
async function onWechatLogin() {
  wechatLoading.value = true;
  try {
    const data = await wechatLogin({ code: `mock_ui_${Date.now()}`, nickname: '微信用户' });
    userStore.setTokens(data.accessToken, data.refreshToken);
    if (data?.passwordExpired) localStorage.setItem('lunarxanadu_force_password_change', '1');
    message.success('登录成功');
    router.replace('/');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    wechatLoading.value = false;
  }
}

// 响应式状态/监听：ldapConfig（LDAP 配置）
const ldapConfig = reactive({ enabled: false });
// 响应式状态/监听：ldapLoading（LDAP 加载状态）
const ldapLoading = ref(false);
// 方法说明：loadLdapConfig —— 加载 LDAP 配置
async function loadLdapConfig() {
  try {
    Object.assign(ldapConfig, (await getLdapConfig()) || {});
  } catch {
    ldapConfig.enabled = false;
  }
}
// 方法说明：onLdapLogin —— 事件 LDAP 登录
async function onLdapLogin() {
  if (!form.account.trim() || !form.password) {
    message.warning('请输入 LDAP 账号和密码');
    return;
  }
  ldapLoading.value = true;
  try {
    const data = await ldapLogin({ username: form.account.trim(), password: form.password });
    userStore.setTokens(data.accessToken, data.refreshToken);
    if (data.passwordExpired) localStorage.setItem('lunarxanadu_force_password_change', '1');
    message.success('登录成功');
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/';
    router.replace(redirect.startsWith('/') ? redirect : '/');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    ldapLoading.value = false;
  }
}

// 响应式状态/监听：qrModal（二维码弹窗状态）
const qrModal = reactive({ open: false, ticket: '', image: '', status: 'pending', timer: null });
// 方法说明：stopQrPolling —— 停止二维码 Polling
function stopQrPolling() {
  if (qrModal.timer) {
    clearInterval(qrModal.timer);
    qrModal.timer = null;
  }
}
// 方法说明：startQrLogin —— 启动二维码登录
async function startQrLogin() {
  stopQrPolling();
  qrModal.image = '';
  qrModal.status = 'pending';
  try {
    const data = await createQrLogin();
    qrModal.ticket = data.ticket;
    qrModal.image = await QRCode.toDataURL(data.content, { width: 220, margin: 1 });
    qrModal.timer = setInterval(pollQrLogin, 2000);
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 方法说明：pollQrLogin —— poll 二维码登录
async function pollQrLogin() {
  if (!qrModal.ticket || !qrModal.open) return;
  try {
    const data = await getQrLoginStatus(qrModal.ticket);
    if (data?.status === 'confirmed' && data.tokens?.accessToken) {
      stopQrPolling();
      userStore.setTokens(data.tokens.accessToken, data.tokens.refreshToken);
      if (data.tokens.passwordExpired) localStorage.setItem('lunarxanadu_force_password_change', '1');
      message.success('扫码登录成功');
      qrModal.open = false;
      const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/';
      router.replace(redirect.startsWith('/') ? redirect : '/');
    } else if (data?.status === 'expired') {
      stopQrPolling();
      qrModal.status = 'expired';
    }
  } catch {
    // 轮询异常时忽略，等待下一次轮询。
  }
}
// 方法说明：openQrLogin —— 打开二维码登录
async function openQrLogin() {
  qrModal.open = true;
  await startQrLogin();
}
// 方法说明：closeQrLogin —— 关闭二维码登录
function closeQrLogin() {
  stopQrPolling();
  qrModal.open = false;
}

onMounted(() => {
  loadCaptcha();
  loadOAuthProviders();
  loadWechatConfig();
  loadLdapConfig();
});
onUnmounted(stopQrPolling);
</script>

<style scoped>
.login-page {
  position: relative;
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background: linear-gradient(135deg, #0f2027 0%, #203a43 45%, #2c5364 100%);
  padding: 24px;
  box-sizing: border-box;
}
.login-tools {
  position: fixed;
  top: 16px;
  right: 20px;
  display: flex;
  align-items: center;
  gap: 8px;
  z-index: 10;
}
.login-tools :deep(.ant-btn) {
  color: #fff;
}
.login-card {
  width: 400px;
  max-width: 100%;
  padding: 32px 32px 24px;
  border-radius: 14px;
  background: var(--lx-bg-container);
  color: var(--lx-text);
  box-shadow: 0 20px 50px rgba(0, 0, 0, 0.25);
}
.login-header {
  text-align: center;
  margin-bottom: 24px;
}
.login-logo {
  width: 52px;
  height: 52px;
  margin: 0 auto 12px;
  border-radius: 14px;
  background: var(--lx-primary);
  color: #fff;
  font-size: 26px;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
}
.login-header h1 {
  margin: 0 0 6px;
  font-size: 24px;
}
.login-header p {
  margin: 0;
  color: var(--lx-text-secondary);
}
.login-tip {
  margin-top: 16px;
  text-align: center;
  color: var(--lx-text-secondary);
  font-size: 12px;
}
.oauth-buttons {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-top: 16px;
}
.qr-box {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 12px;
}
.qr-image {
  width: 220px;
  height: 220px;
  border: 1px solid #f0f0f0;
  border-radius: 8px;
  padding: 6px;
  box-sizing: border-box;
}
.qr-tip {
  color: #8c8c8c;
  font-size: 12px;
  text-align: center;
}
.captcha-row {
  display: flex;
  gap: 8px;
  align-items: center;
}
.captcha-image {
  width: 120px;
  height: 40px;
  flex: 0 0 120px;
  border: 1px solid #d9d9d9;
  border-radius: 6px;
  cursor: pointer;
  object-fit: cover;
}
</style>
