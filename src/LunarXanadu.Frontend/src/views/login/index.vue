<!--
  登录页（login/index.vue）
  业务定位：系统统一认证入口，支持账号密码（可选图形验证码）、GitHub/Gitee 等 OAuth2 第三方登录、
  微信 Mock 登录、LDAP/AD 域账号登录以及二维码扫码登录。
  交互流程：账号密码表单校验后调用 userStore.login，若返回密码过期则写入本地强制改密标记并按 redirect 站内回跳；
  第三方登录获取授权地址后整页跳转；扫码登录创建票据生成二维码并每 2 秒轮询确认状态，确认后写入令牌关闭弹窗并跳转。
  页面右上角提供中英文切换与明暗主题切换，卸载时停止扫码轮询。
  视觉背景：参考 GitHub 优秀后台项目（soybean-admin 流体色块、vue-pure-admin 波浪线、vue3-element-admin 品牌淡彩底与点阵）
          采用纯 CSS/SVG 绘制流动色块、丝带曲线与点阵背景，亮色与暗色主题自动切换配色；不引入外部图片，不改动登录卡片与输入框结构。
-->
<template>
  <div class="login-page">
    <!-- 背景装饰层：仅负责视觉氛围，不承载交互，整体设置 aria-hidden 且 pointer-events:none 避免影响表单与无障碍阅读 -->
    <div class="login-bg" aria-hidden="true">
      <svg class="login-bg-scene" viewBox="0 0 1600 1000" preserveAspectRatio="xMidYMid slice" fill="none">
        <defs>
          <!-- 顶部右侧流体色块渐变：品牌主色向天蓝过渡，边缘半透明融入底色 -->
          <linearGradient id="lx-login-blob-a" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" class="login-stop-a-start" />
            <stop offset="55%" class="login-stop-a-mid" />
            <stop offset="100%" class="login-stop-a-end" />
          </linearGradient>
          <!-- 底部左侧流体色块渐变：靛蓝向紫罗兰过渡，与右上色块形成对角平衡 -->
          <linearGradient id="lx-login-blob-b" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" class="login-stop-b-start" />
            <stop offset="100%" class="login-stop-b-end" />
          </linearGradient>
          <!-- 右下辅助色块渐变：青蓝向薄雾紫过渡，增加画面纵深 -->
          <linearGradient id="lx-login-blob-c" x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" class="login-stop-c-start" />
            <stop offset="100%" class="login-stop-c-end" />
          </linearGradient>
          <!-- 丝带线条渐变：贯穿画面的细曲线，颜色随品牌主色变化 -->
          <linearGradient id="lx-login-silk" x1="0" y1="1" x2="1" y2="0">
            <stop offset="0%" class="login-stop-silk-start" />
            <stop offset="50%" class="login-stop-silk-mid" />
            <stop offset="100%" class="login-stop-silk-end" />
          </linearGradient>
        </defs>
        <!-- 流体色块 A：右上大色块，采用有机曲边轮廓（参考 soybean-admin 波浪色块思路自行绘制） -->
        <g class="login-bg-blob login-bg-blob--a">
          <path
            d="M 668 0 C 1037 0 1337 299 1337 668 C 1337 1037 1037 1337 668 1337 C 523 1337 337 1236 371 1094 C 434 825 0 893 0 668 C 0 299 299 0 668 0 Z"
            fill="url(#lx-login-blob-a)"
            transform="translate(940 -480) scale(1.12)"
          />
        </g>
        <!-- 流体色块 B：左下大色块，与右上色块对角呼应 -->
        <g class="login-bg-blob login-bg-blob--b">
          <path
            d="M 668 0 C 1037 0 1337 299 1337 668 C 1337 1037 1037 1337 668 1337 C 523 1337 337 1236 371 1094 C 434 825 0 893 0 668 C 0 299 299 0 668 0 Z"
            fill="url(#lx-login-blob-b)"
            transform="translate(-620 520) rotate(-18 668 668) scale(1.04)"
          />
        </g>
        <!-- 流体色块 C：右下小色块，半透明薄雾感 -->
        <g class="login-bg-blob login-bg-blob--c">
          <path
            d="M 668 0 C 1037 0 1337 299 1337 668 C 1337 1037 1037 1337 668 1337 C 523 1337 337 1236 371 1094 C 434 825 0 893 0 668 C 0 299 299 0 668 0 Z"
            fill="url(#lx-login-blob-c)"
            transform="translate(1180 520) rotate(24 668 668) scale(0.58)"
          />
        </g>
        <!-- 丝带曲线：三条贯穿画面的细曲线，模拟玻璃/丝绸流光，低透明度避免喧宾夺主 -->
        <g class="login-bg-silk">
          <path d="M -80 820 C 260 660 520 800 820 590 C 1080 408 1340 444 1700 236" stroke="url(#lx-login-silk)" stroke-width="2" stroke-linecap="round" />
          <path d="M -80 884 C 280 724 556 860 862 654 C 1120 482 1390 520 1700 320" stroke="url(#lx-login-silk)" stroke-width="1.1" stroke-linecap="round" opacity="0.62" />
          <path d="M -120 148 C 240 310 480 220 760 330 C 1010 428 1200 366 1440 470" stroke="url(#lx-login-silk)" stroke-width="1.2" stroke-linecap="round" opacity="0.45" />
        </g>
      </svg>
      <!-- 点阵层：细密圆点在中心区域逐渐消退，增加质感同时不干扰中央登录卡片 -->
      <span class="login-bg-dots"></span>
      <!-- 柔光层：在登录卡片后方形成一圈柔和提亮，使白色卡片自然浮起 -->
      <span class="login-bg-halo"></span>
    </div>
    <!-- 右上角工具区：语言切换与明暗主题切换，不参与登录表单提交 -->
    <div class="login-tools">
      <a-button type="text" data-testid="login-locale" @click="toggleLocale">
        {{ localeStore.isEnglish ? '中文' : 'EN' }}
      </a-button>
      <a-button type="text" data-testid="login-theme-toggle" @click="themeStore.toggleMode()">
        <BulbFilled v-if="themeStore.isDark" />
        <BulbOutlined v-else />
      </a-button>
    </div>
    <!-- 主登录卡片：品牌头、账号密码登录表单、其他登录方式按钮 -->
    <div class="login-card">
      <!-- 品牌标题区：读取当前租户品牌配置渲染 Logo 图片或文字标记、品牌名称与副标题 -->
      <div class="login-header" data-testid="login-brand">
        <div class="login-logo">
          <img v-if="brandingStore.logoUrl" :src="brandingStore.logoUrl" alt="logo" />
          <span v-else>{{ brandingStore.displayMark }}</span>
        </div>
        <h1>{{ brandingStore.brandName || 'LunarXanadu' }}</h1>
        <p>{{ brandingStore.brandSubtitle || t('login.subtitle') }}</p>
      </div>
      <!-- 无菜单权限提示：外部账号登录成功后未分配任何页面菜单时，由路由守卫退回本页并说明原因 -->
      <a-alert
        v-if="noMenuNotice"
        class="login-alert"
        type="warning"
        show-icon
        message="当前账号暂无可用菜单权限"
        description="该账号已完成认证，但尚未分配任何可登录的页面菜单，请联系管理员分配角色后再登录。"
        data-testid="login-no-menu-alert"
      />
      <!-- 账号密码登录表单：包含账号、密码与按开关显示的图形验证码；租户由后端按账号自动解析，无需用户选择 -->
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
        <!-- 两步验证动态码：账号启用 TOTP 后登录时必填 6 位动态验证码，未启用时留空即可 -->
        <a-form-item :label="t('login.totp', '动态验证码')" name="totpCode">
          <a-input
            v-model:value="form.totpCode"
            size="large"
            :placeholder="t('login.totpPlaceholder', '启用两步验证时请输入 6 位动态码')"
            :maxlength="8"
            autocomplete="one-time-code"
            data-testid="login-totp"
          />
        </a-form-item>
        <!-- 记住密码选项：勾选后登录成功时以设备密钥加密保存账号密码，下次打开自动回填；公共设备建议不勾选 -->
        <div class="login-remember-row">
          <a-checkbox
            v-model:checked="rememberMe"
            :disabled="!rememberSupported"
            data-testid="login-remember"
            @change="onRememberChange"
          >
            {{ t('login.rememberPassword') }}
          </a-checkbox>
          <span class="login-remember-tip" :title="rememberHint">{{ rememberHint }}</span>
        </div>
        <!-- 图形验证码：后端开启时显示，点击验证码图片可重新获取 -->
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
      <!-- 第三方 OAuth2 登录按钮：仅渲染后端已启用的 GitHub/Gitee 等提供方 -->
      <div v-if="oauthProviders.length" class="oauth-buttons">
        <a-button v-for="item in oauthProviders" :key="item.name" block @click="onOAuthLogin(item)">
          使用 {{ item.name }} 登录
        </a-button>
      </div>
      <!-- 微信登录入口：当前仅在 Log 模拟（Mock）模式下展示快捷登录按钮 -->
      <div v-if="wechatConfig.enabled && wechatConfig.mode === 'Mock'" class="oauth-buttons">
        <a-button block data-testid="wechat-login" :loading="wechatLoading" @click="onWechatLogin">
          {{ t('login.wechatLogin') }}
        </a-button>
      </div>
      <!-- 其他登录方式：LDAP/AD 域账号登录（按配置显示）与扫码登录入口 -->
      <div class="oauth-buttons">
        <a-button v-if="ldapConfig.enabled" block data-testid="ldap-login" :loading="ldapLoading" @click="onLdapLogin">
          LDAP / AD 登录
        </a-button>
        <a-button block data-testid="qr-login-open" @click="openQrLogin">扫码登录</a-button>
      </div>
      <div class="login-tip">{{ t('login.tip') }}</div>
    </div>
    <!-- 扫码登录弹窗：展示二维码、过期提醒与刷新按钮，关闭或取消时停止轮询 -->
    <a-modal v-model:open="qrModal.open" title="扫码登录" :footer="null" width="320px" destroy-on-close @cancel="closeQrLogin">
      <!-- 二维码内容区：图片由后端返回的票据内容在前端生成 -->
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
import { computed, onMounted, onUnmounted, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import QRCode from 'qrcode';
import { BulbFilled, BulbOutlined, LockOutlined, UserOutlined } from '@ant-design/icons-vue';
import { useUserStore } from '../../stores/user';
import { useThemeStore } from '../../stores/theme';
import { useLocaleStore } from '../../stores/locale';
import { useBrandingStore } from '../../stores/branding';
import { createQrLogin, getCaptcha, getLdapConfig, getOAuthAuthorizeUrl, getOAuthProviders, getQrLoginStatus, getWechatConfig, ldapLogin, wechatLogin } from '../../api/auth';
import {
  clearRememberedCredentials,
  isRememberPasswordSupported,
  loadRememberedCredentials,
  saveRememberedCredentials,
} from '../../utils/rememberPassword';

// 路由对象用于读取登录成功后的 redirect 回跳地址并执行站内导航。
const route = useRoute();
const router = useRouter();
// 用户 store 负责账号密码登录请求与访问/刷新令牌写入。
const userStore = useUserStore();
// 主题 store 控制明暗模式切换。
const themeStore = useThemeStore();
// 语言 store 提供多语言文案并维护当前语言。
const localeStore = useLocaleStore();
// 品牌 store 保存当前租户 Logo、品牌名称与副标题，登录页打开时强制刷新一次公开品牌配置。
const brandingStore = useBrandingStore();
// 多语言翻译快捷函数：从 localeStore 按 key 取文案，支持兜底文案与插值参数。
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 路由守卫在登录账号没有任何页面菜单时会退回 /login?reason=no-menu，据此在登录页展示明确提示。
const noMenuNotice = computed(() => route.query.reason === 'no-menu');
// 账号密码登录提交中的按钮加载状态，防止重复提交。
const loading = ref(false);

// 账号密码登录表单：默认账号 admin 方便演示；租户由后端根据账号自动解析，表单不再收集租户。
const form = reactive({
  account: 'admin',
  password: '',
  captchaCode: '',
  // 两步验证动态码：启用 TOTP 后由认证器生成 6 位数字，未启用时为空
  totpCode: '',
});
// “记住密码”勾选状态：默认不勾选，读取到本地加密凭据后自动置为 true 并回填账号密码。
const rememberMe = ref(false);
// 当前浏览器是否支持基于 Web Crypto 与 IndexedDB 的安全凭据保存。
const rememberSupported = ref(isRememberPasswordSupported());
// 记住密码提示文案：支持时说明仅本机加密保存，不支持时提示需要 HTTPS 或 localhost。
const rememberHint = computed(() =>
  rememberSupported.value ? t('login.rememberPasswordTip') : t('login.rememberUnsupported'),
);

// 图形验证码状态：enabled 控制表单项显隐，id 为服务端验证码标识，image 为验证码图片 Data URL。
const captcha = reactive({
  enabled: false,
  id: '',
  image: '',
});

// 表单校验规则：账号密码必填；验证码仅在服务端开启时才校验必填，随语言切换自动更新提示文案。
const rules = computed(() => ({
  account: [{ required: true, message: t('login.accountRequired'), trigger: 'blur' }],
  password: [{ required: true, message: t('login.passwordRequired'), trigger: 'blur' }],
  captchaCode: [
    {
      validator: (_, value) => {
        // 验证码功能关闭时不要求填写，直接通过校验。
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

// 在中文与英文之间切换界面语言，触发所有使用 t() 的文案重新渲染。
function toggleLocale() {
  localeStore.setLocale(localeStore.isEnglish ? 'zh-CN' : 'en-US');
}

// 获取图形验证码：接口返回开启状态、captchaId 与图片；关闭时清空已填写的验证码；请求失败降级为关闭。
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

// 读取登录页本地已记住的账号密码：解密成功时回填表单并勾选“记住密码”，失败或不存在则保持空值。
async function restoreRememberedCredentials() {
  if (!rememberSupported.value) return;
  const saved = await loadRememberedCredentials();
  if (!saved) return;
  form.account = saved.account;
  form.password = saved.password;
  rememberMe.value = true;
}
// “记住密码”勾选变化：取消勾选时立即清除本地保存的加密凭据，避免用户以为已关闭但仍残留。
function onRememberChange(event) {
  if (!event?.target?.checked) {
    clearRememberedCredentials();
  }
}
// 登录成功后按“记住密码”选项保存或清除凭据：仅在支持安全存储的环境保存，失败只提示不影响登录。
async function persistRememberedCredentials() {
  if (!rememberMe.value) {
    clearRememberedCredentials();
    return;
  }
  if (!rememberSupported.value) {
    message.warning(t('login.rememberUnsupported'));
    return;
  }
  try {
    await saveRememberedCredentials(form.account.trim(), form.password);
  } catch {
    message.warning(t('login.rememberSaveFailed'));
  }
}

// 账号密码登录提交：整理参数（仅验证码启用时携带验证码），登录成功后处理记住密码、密码过期提示并按站内 redirect 跳转。
async function onSubmit() {
  loading.value = true;
  try {
    const payload = {
      account: form.account.trim(),
      password: form.password,
      captchaId: captcha.enabled ? captcha.id : undefined,
      captchaCode: captcha.enabled ? form.captchaCode.trim() : undefined,
      // 启用两步验证的账号必须提供 6 位动态码；未启用的账号留空即可通过后端校验
      totpCode: form.totpCode.trim() || undefined,
    };
    // 账号密码直接提交，后端按账号+密码自动匹配账号所属租户并在登录结果中返回 tenantId。
    const data = await userStore.login(payload);
    // 登录成功后再保存或清除“记住密码”凭据，登录失败不会覆盖原有记录。
    await persistRememberedCredentials();
    // 后端标记密码已过期时写入本地标记，后续路由守卫/页面据此强制提示修改密码。
    if (data?.passwordExpired) {
      localStorage.setItem('lunarxanadu_force_password_change', '1');
      message.warning('密码已过期，请及时修改密码');
    }
    message.success(t('login.success'));
    // 仅接受以 “/” 开头的站内路径作为回跳目标，防止开放重定向；否则回首页。
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/';
    router.replace(redirect.startsWith('/') ? redirect : '/');
  } catch {
    // 登录失败后清空验证码与动态码并刷新图形验证码，错误提示已由 http 拦截器统一展示。
    form.captchaCode = '';
    form.totpCode = '';
    await loadCaptcha();
  } finally {
    loading.value = false;
  }
}

// 已启用的第三方 OAuth2 登录提供方列表，用于渲染对应登录按钮。
const oauthProviders = ref([]);
// 加载 OAuth2 提供方配置并过滤出 enabled 的项；请求失败时展示为空列表，不影响账号登录。
async function loadOAuthProviders() {
  try {
    const list = (await getOAuthProviders()) || [];
    oauthProviders.value = list.filter((item) => item.enabled);
  } catch {
    oauthProviders.value = [];
  }
}
// 发起第三方 OAuth2 登录：向服务端请求当前提供方的授权地址，拿到后整页跳转到第三方授权页。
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

// 微信登录配置：enabled 控制入口显示，mode 为 Mock 时前端允许模拟微信授权登录。
const wechatConfig = reactive({ enabled: false, mode: 'Mock' });
// 微信 Mock 登录请求中的按钮加载状态。
const wechatLoading = ref(false);
// 加载微信登录配置；失败时关闭微信入口，避免展示不可用按钮。
async function loadWechatConfig() {
  try {
    Object.assign(wechatConfig, (await getWechatConfig()) || {});
  } catch {
    wechatConfig.enabled = false;
  }
}
// 微信 Mock 登录：生成一次性模拟 code 调用后端换取令牌，写入用户 store 后处理密码过期标记并按站内 redirect 回跳；
// 若自动注册的微信账号尚未分配角色菜单，路由守卫会注销令牌并退回登录页展示无权限提示，避免停留在 404 无法重新登录。
async function onWechatLogin() {
  wechatLoading.value = true;
  try {
    const data = await wechatLogin({ code: `mock_ui_${Date.now()}`, nickname: '微信用户' });
    userStore.setTokens(data.accessToken, data.refreshToken);
    // 即使走微信登录，后端仍可能返回本地关联账号密码过期标记。
    if (data?.passwordExpired) localStorage.setItem('lunarxanadu_force_password_change', '1');
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/';
    await router.replace(redirect.startsWith('/') ? redirect : '/');
    // 仅当路由守卫已放行进入业务页面时才提示登录成功，避免无权限账号误报成功。
    if (router.currentRoute.value.path !== '/login') {
      message.success('登录成功');
    }
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    wechatLoading.value = false;
  }
}

// LDAP/AD 登录配置：仅当后端启用 LDAP 时展示域账号登录按钮。
const ldapConfig = reactive({ enabled: false });
// LDAP 登录请求中的按钮加载状态。
const ldapLoading = ref(false);
// 加载 LDAP 配置；获取失败则隐藏 LDAP 登录入口。
async function loadLdapConfig() {
  try {
    Object.assign(ldapConfig, (await getLdapConfig()) || {});
  } catch {
    ldapConfig.enabled = false;
  }
}
// LDAP/AD 登录：复用账号密码表单作为域账号凭据，前端先校验非空，成功后写入双令牌并按 redirect 回跳。
async function onLdapLogin() {
  if (!form.account.trim() || !form.password) {
    message.warning('请输入 LDAP 账号和密码');
    return;
  }
  ldapLoading.value = true;
  try {
    const data = await ldapLogin({ username: form.account.trim(), password: form.password });
    userStore.setTokens(data.accessToken, data.refreshToken);
    // LDAP/AD 登录同样复用“记住密码”选项，按勾选状态加密保存或清除本地凭据。
    await persistRememberedCredentials();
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

// 扫码登录弹窗状态：open 控制弹窗显隐，ticket 为后端票据，image 为前端生成的二维码，
// status 取 pending/expired，timer 保存轮询定时器句柄。
const qrModal = reactive({ open: false, ticket: '', image: '', status: 'pending', timer: null });
// 停止扫码状态轮询：清除定时器并置空句柄，供刷新、关闭、成功和卸载时复用，避免重复定时器或泄漏。
function stopQrPolling() {
  if (qrModal.timer) {
    clearInterval(qrModal.timer);
    qrModal.timer = null;
  }
}
// 启动/刷新扫码登录：先停掉旧轮询并清空旧图，向后端申请新票据，用 qrcode 生成 220px Data URL，随后每 2 秒查询确认状态。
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
// 轮询扫码票据状态：已确认且返回访问令牌时停止轮询、写入双令牌、处理密码过期标记并关闭弹窗回跳；
// 票据过期时停止轮询并标记 expired 让弹窗提示刷新；单次网络异常直接忽略等待下一轮。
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
// 打开扫码登录弹窗并立即生成一张新二维码开始轮询。
async function openQrLogin() {
  qrModal.open = true;
  await startQrLogin();
}
// 关闭扫码登录弹窗（包括点击遮罩/取消触发）：停止轮询防止后台继续查询票据。
function closeQrLogin() {
  stopQrPolling();
  qrModal.open = false;
}

onMounted(() => {
  // 首屏加载当前租户公开品牌配置（Logo/品牌名称/副标题），并并行初始化验证码与扩展登录配置。
  brandingStore.load(true);
  restoreRememberedCredentials();
  loadCaptcha();
  loadOAuthProviders();
  loadWechatConfig();
  loadLdapConfig();
});
// 离开登录页时停止可能仍在运行的扫码轮询，防止定时器泄漏与已卸载组件继续跳转。
onUnmounted(stopQrPolling);
</script>

<style scoped>
/* 登录页根容器：默认使用品牌淡彩底（参考 vue3-element-admin 清爽浅色品牌背景），通过 CSS 变量统一控制色块、丝带、点阵与主题切换 */
.login-page {
  /* 亮色背景基底：冷白到淡蓝紫渐变，避免大面积纯白显得单调 */
  --login-base-start: #f9fbff;
  --login-base-mid: #eef5ff;
  --login-base-end: #f5f2ff;
  --login-wash-a: rgba(59, 130, 246, 0.12);
  --login-wash-b: rgba(129, 140, 248, 0.13);
  /* 流体色块配色：天蓝/蓝/靛蓝、靛紫/紫罗兰、青/淡紫三组柔和渐变 */
  --login-blob-a-start: #60a5fa;
  --login-blob-a-mid: #3b82f6;
  --login-blob-a-end: #6366f1;
  --login-blob-b-start: #818cf8;
  --login-blob-b-end: #c084fc;
  --login-blob-c-start: #67e8f9;
  --login-blob-c-end: #a78bfa;
  --login-blob-a-opacity: 0.5;
  --login-blob-b-opacity: 0.34;
  --login-blob-c-opacity: 0.26;
  --login-blob-blend: multiply;
  /* 丝带曲线与点阵颜色 */
  --login-silk-start: var(--lx-primary, #1677ff);
  --login-silk-mid: #6366f1;
  --login-silk-end: #22d3ee;
  --login-silk-opacity: 0.5;
  --login-dot-color: rgba(22, 119, 255, 0.18);
  --login-halo-color: rgba(255, 255, 255, 0.78);
  --login-mobile-glow-a: rgba(59, 130, 246, 0.22);
  --login-mobile-glow-b: rgba(129, 140, 248, 0.2);
  /* 右上角工具按钮颜色与悬浮底色：亮色背景下用深色图标保证可读 */
  --login-tools-color: #334155;
  --login-tool-hover-bg: rgba(22, 119, 255, 0.08);
  position: relative;
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background:
    radial-gradient(60% 52% at 92% 6%, var(--login-wash-a), transparent 66%),
    radial-gradient(56% 50% at 6% 94%, var(--login-wash-b), transparent 70%),
    linear-gradient(135deg, var(--login-base-start) 0%, var(--login-base-mid) 48%, var(--login-base-end) 100%);
  padding: 24px;
  box-sizing: border-box;
  overflow: hidden;
  isolation: isolate;
  transition: background 0.3s ease;
}
/* 暗色主题覆盖：同一套流体色块与丝带切换为深蓝紫底 + 明亮蓝紫青渐变，通过 screen 混合呈现柔光质感 */
:global(html[data-theme='dark'] .login-page) {
  --login-base-start: #050916;
  --login-base-mid: #08122b;
  --login-base-end: #0d1030;
  --login-wash-a: rgba(37, 99, 235, 0.18);
  --login-wash-b: rgba(99, 102, 241, 0.16);
  --login-blob-a-start: #1d4ed8;
  --login-blob-a-mid: #2563eb;
  --login-blob-a-end: #38bdf8;
  --login-blob-b-start: #4f46e5;
  --login-blob-b-end: #a855f7;
  --login-blob-c-start: #22d3ee;
  --login-blob-c-end: #818cf8;
  --login-blob-a-opacity: 0.42;
  --login-blob-b-opacity: 0.34;
  --login-blob-c-opacity: 0.24;
  --login-blob-blend: screen;
  --login-silk-start: #60a5fa;
  --login-silk-mid: #818cf8;
  --login-silk-end: #22d3ee;
  --login-silk-opacity: 0.42;
  --login-dot-color: rgba(148, 197, 255, 0.16);
  --login-halo-color: rgba(59, 130, 246, 0.12);
  --login-mobile-glow-a: rgba(37, 99, 235, 0.36);
  --login-mobile-glow-b: rgba(99, 102, 241, 0.3);
  --login-tools-color: rgba(255, 255, 255, 0.88);
  --login-tool-hover-bg: rgba(255, 255, 255, 0.1);
}
/* 背景装饰容器：固定在根容器内部最底层，不拦截鼠标事件，避免与登录表单/主题工具按钮抢层级 */
.login-bg {
  position: absolute;
  inset: 0;
  z-index: 0;
  overflow: hidden;
  pointer-events: none;
}
/* SVG 流体场景：铺满视口并裁切多余部分，色块与丝带由 SVG 路径与 CSS 变量渐变绘制 */
.login-bg-scene {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
}
/* 渐变色标：通过 CSS 类绑定 stop-color 与 stop-opacity，便于暗色主题统一覆盖配色 */
.login-stop-a-start {
  stop-color: var(--login-blob-a-start);
  stop-opacity: 0.95;
}
.login-stop-a-mid {
  stop-color: var(--login-blob-a-mid);
  stop-opacity: 0.85;
}
.login-stop-a-end {
  stop-color: var(--login-blob-a-end);
  stop-opacity: 0.65;
}
.login-stop-b-start {
  stop-color: var(--login-blob-b-start);
  stop-opacity: 0.9;
}
.login-stop-b-end {
  stop-color: var(--login-blob-b-end);
  stop-opacity: 0.55;
}
.login-stop-c-start {
  stop-color: var(--login-blob-c-start);
  stop-opacity: 0.85;
}
.login-stop-c-end {
  stop-color: var(--login-blob-c-end);
  stop-opacity: 0.45;
}
.login-stop-silk-start {
  stop-color: var(--login-silk-start);
}
.login-stop-silk-mid {
  stop-color: var(--login-silk-mid);
}
.login-stop-silk-end {
  stop-color: var(--login-silk-end);
}
/* 流体色块：使用外层分组做缓慢漂移动画，内层 path 保留静态 SVG 定位变换，互不覆盖 */
.login-bg-blob {
  mix-blend-mode: var(--login-blob-blend);
  will-change: transform;
  animation: login-blob-a 26s ease-in-out infinite alternate;
}
.login-bg-blob--a {
  opacity: var(--login-blob-a-opacity);
}
.login-bg-blob--b {
  opacity: var(--login-blob-b-opacity);
  animation: login-blob-b 32s ease-in-out infinite alternate;
  animation-delay: -9s;
}
.login-bg-blob--c {
  opacity: var(--login-blob-c-opacity);
  animation: login-blob-c 22s ease-in-out infinite alternate;
  animation-delay: -14s;
}
/* 丝带曲线组：整体极低透明度，叠加在流体色块之上形成丝绸般流动纹理 */
.login-bg-silk {
  opacity: var(--login-silk-opacity);
  animation: login-silk-drift 28s ease-in-out infinite alternate;
  will-change: transform;
}
/* 点阵层：细密圆点配合径向遮罩向四周渐隐，增加科技质感但不干扰中央登录表单 */
.login-bg-dots {
  position: absolute;
  inset: 0;
  background-image: radial-gradient(var(--login-dot-color) 1.1px, transparent 1.1px);
  background-size: 28px 28px;
  -webkit-mask-image: radial-gradient(ellipse 64% 58% at 50% 50%, #000 0%, rgba(0, 0, 0, 0.35) 54%, transparent 78%);
  mask-image: radial-gradient(ellipse 64% 58% at 50% 50%, #000 0%, rgba(0, 0, 0, 0.35) 54%, transparent 78%);
}
/* 柔光层：在登录卡片后方形成一圈柔和提亮，使卡片从流动背景中自然浮起 */
.login-bg-halo {
  position: absolute;
  inset: 0;
  background: radial-gradient(ellipse 42% 52% at 50% 50%, var(--login-halo-color) 0%, transparent 68%);
}
/* 流体色块 A：右上大色块缓慢向左下漂移，模拟云层流动 */
@keyframes login-blob-a {
  0% {
    transform: translate3d(0, 0, 0) scale(1);
  }
  100% {
    transform: translate3d(-26px, 20px, 0) scale(1.025);
  }
}
/* 流体色块 B：左下大色块缓慢反向漂移 */
@keyframes login-blob-b {
  0% {
    transform: translate3d(0, 0, 0) scale(1);
  }
  100% {
    transform: translate3d(24px, -18px, 0) scale(1.03);
  }
}
/* 流体色块 C：右下小色块轻微呼吸漂移 */
@keyframes login-blob-c {
  0% {
    transform: translate3d(0, 0, 0) scale(1);
  }
  100% {
    transform: translate3d(-14px, -16px, 0) scale(1.04);
  }
}
/* 丝带曲线轻微横向漂移 */
@keyframes login-silk-drift {
  0% {
    transform: translate3d(-12px, 0, 0);
  }
  100% {
    transform: translate3d(14px, -10px, 0);
  }
}
/* 系统减弱动态效果时停止全部背景动画，保持静态美感且不引起不适 */
@media (prefers-reduced-motion: reduce) {
  .login-bg-blob,
  .login-bg-silk {
    animation: none;
  }
}
/* 手机端背景适配：隐藏横向铺展的 SVG 场景，改用上下两处柔和品牌色光晕承托卡片，并缩小点阵间距 */
@media (max-width: 768px) {
  .login-bg-scene {
    display: none;
  }
  .login-bg {
    background:
      radial-gradient(74% 34% at 100% 0%, var(--login-mobile-glow-a), transparent 72%),
      radial-gradient(76% 36% at 4% 100%, var(--login-mobile-glow-b), transparent 74%);
  }
  .login-bg-dots {
    background-size: 22px 22px;
    -webkit-mask-image: radial-gradient(ellipse 88% 72% at 50% 50%, #000 8%, transparent 78%);
    mask-image: radial-gradient(ellipse 88% 72% at 50% 50%, #000 8%, transparent 78%);
  }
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
  color: var(--login-tools-color);
}
.login-tools :deep(.ant-btn:hover) {
  color: var(--login-tools-color);
  background: var(--login-tool-hover-bg);
}
.login-card {
  width: 400px;
  max-width: 100%;
  padding: 32px 32px 24px;
  border-radius: 14px;
  background: var(--lx-bg-container);
  color: var(--lx-text);
  box-shadow: 0 20px 50px rgba(0, 0, 0, 0.25);
  /* 仅提升登录卡片的层叠上下文使其显示在背景装饰层之上，原有尺寸、内边距、圆角与输入框样式保持不变 */
  position: relative;
  z-index: 1;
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
  overflow: hidden;
}
/* Logo 图片：等比缩放并完整显示在品牌方形容器内，兼容透明 PNG/SVG */
.login-logo img {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.login-header h1 {
  margin: 0 0 6px;
  font-size: 24px;
}
.login-header p {
  margin: 0;
  color: var(--lx-text-secondary);
}
.login-alert {
  margin-bottom: 16px;
}
/* 记住密码行：左侧复选框，右侧说明文字在窄屏下自动换行且保持紧凑 */
.login-remember-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  margin: -6px 0 14px;
}
.login-remember-tip {
  flex: 1;
  text-align: right;
  font-size: 11px;
  line-height: 1.35;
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
