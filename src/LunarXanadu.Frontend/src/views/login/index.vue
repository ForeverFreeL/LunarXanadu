<template>
  <div class="login-page">
    <div class="login-card">
      <div class="login-header">
        <div class="login-logo">L</div>
        <h1>LunarXanadu</h1>
        <p>自研通用权限开发框架</p>
      </div>
      <a-form :model="form" :rules="rules" layout="vertical" @finish="onSubmit">
        <a-form-item label="账号" name="account">
          <a-input v-model:value="form.account" size="large" placeholder="请输入账号" allow-clear>
            <template #prefix><UserOutlined /></template>
          </a-input>
        </a-form-item>
        <a-form-item label="密码" name="password">
          <a-input-password v-model:value="form.password" size="large" placeholder="请输入密码">
            <template #prefix><LockOutlined /></template>
          </a-input-password>
        </a-form-item>
        <a-form-item v-if="captcha.enabled" label="验证码" name="captchaCode">
          <div class="captcha-row">
            <a-input
              v-model:value="form.captchaCode"
              size="large"
              placeholder="请输入验证码"
              :maxlength="6"
              autocomplete="off"
            />
            <img
              :src="captcha.image"
              alt="验证码"
              title="点击刷新验证码"
              class="captcha-image"
              @click="loadCaptcha"
            />
          </div>
        </a-form-item>
        <a-button type="primary" html-type="submit" size="large" block :loading="loading">
          登 录
        </a-button>
      </a-form>
      <div class="login-tip">默认账号：admin / Admin@123456</div>
    </div>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { LockOutlined, UserOutlined } from '@ant-design/icons-vue';
import { useUserStore } from '../../stores/user';
import { getCaptcha } from '../../api/auth';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const loading = ref(false);

const form = reactive({
  account: 'admin',
  password: '',
  captchaCode: '',
});

const captcha = reactive({
  enabled: false,
  id: '',
  image: '',
});

const rules = {
  account: [{ required: true, message: '请输入账号', trigger: 'blur' }],
  password: [{ required: true, message: '请输入密码', trigger: 'blur' }],
  captchaCode: [
    {
      validator: (_, value) => {
        if (!captcha.enabled) {
          return Promise.resolve();
        }
        return value && value.trim() ? Promise.resolve() : Promise.reject(new Error('请输入验证码'));
      },
      trigger: 'blur',
    },
  ],
};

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
    await userStore.login(payload);
    message.success('登录成功');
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

onMounted(loadCaptcha);
</script>

<style scoped>
.login-page {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background: linear-gradient(135deg, #0f2027 0%, #203a43 45%, #2c5364 100%);
  padding: 24px;
  box-sizing: border-box;
}
.login-card {
  width: 400px;
  max-width: 100%;
  padding: 32px 32px 24px;
  border-radius: 14px;
  background: #fff;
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
  background: #1677ff;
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
  color: rgba(0, 0, 0, 0.45);
}
.login-tip {
  margin-top: 16px;
  text-align: center;
  color: rgba(0, 0, 0, 0.45);
  font-size: 12px;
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
