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
      <div class="login-tip">{{ t('login.tip') }}</div>
    </div>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { BulbFilled, BulbOutlined, LockOutlined, UserOutlined } from '@ant-design/icons-vue';
import { useUserStore } from '../../stores/user';
import { useThemeStore } from '../../stores/theme';
import { useLocaleStore } from '../../stores/locale';
import { getCaptcha, getOAuthAuthorizeUrl, getOAuthProviders, getWechatConfig, wechatLogin } from '../../api/auth';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const themeStore = useThemeStore();
const localeStore = useLocaleStore();
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const loading = ref(false);

const form = reactive({
  account: 'admin',
  password: '',
  tenantId: '',
  captchaCode: '',
});

const captcha = reactive({
  enabled: false,
  id: '',
  image: '',
});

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

function toggleLocale() {
  localeStore.setLocale(localeStore.isEnglish ? 'zh-CN' : 'en-US');
}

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

async function onSubmit() {
  loading.value = true;
  try {
    const payload = {
      account: form.account.trim(),
      password: form.password,
      captchaId: captcha.enabled ? captcha.id : undefined,
      captchaCode: captcha.enabled ? form.captchaCode.trim() : undefined,
    };
    await userStore.login(payload, form.tenantId.trim() || undefined);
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

const oauthProviders = ref([]);
async function loadOAuthProviders() {
  try {
    const list = (await getOAuthProviders()) || [];
    oauthProviders.value = list.filter((item) => item.enabled);
  } catch {
    oauthProviders.value = [];
  }
}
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

const wechatConfig = reactive({ enabled: false, mode: 'Mock' });
const wechatLoading = ref(false);
async function loadWechatConfig() {
  try {
    Object.assign(wechatConfig, (await getWechatConfig()) || {});
  } catch {
    wechatConfig.enabled = false;
  }
}
async function onWechatLogin() {
  wechatLoading.value = true;
  try {
    const data = await wechatLogin({ code: `mock_ui_${Date.now()}`, nickname: '微信用户' });
    userStore.setTokens(data.accessToken, data.refreshToken);
    message.success('登录成功');
    router.replace('/');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    wechatLoading.value = false;
  }
}

onMounted(() => {
  loadCaptcha();
  loadOAuthProviders();
  loadWechatConfig();
});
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
