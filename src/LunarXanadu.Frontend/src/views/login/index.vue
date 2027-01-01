<!--
  登录页（login/index.vue）
  业务定位：系统统一认证入口，支持账号密码（可选图形验证码）、GitHub/Gitee 等 OAuth2 第三方登录、
  微信 Mock 登录、LDAP/AD 域账号登录以及二维码扫码登录。
  交互流程：账号密码表单校验后调用 userStore.login，若返回密码过期则写入本地强制改密标记并按 redirect 站内回跳；
  第三方登录获取授权地址后整页跳转；扫码登录创建票据生成二维码并每 2 秒轮询确认状态，确认后写入令牌关闭弹窗并跳转。
  页面右上角提供中英文切换与明暗主题切换，卸载时停止扫码轮询。
  视觉背景：使用纯 CSS 极光光晕、星点、网格与轨道环叠加出深空夜景背景，不引入外部图片资源，也不改动登录卡片与输入框结构。
-->
<template>
  <div class="login-page">
    <!-- 背景装饰层：仅负责视觉氛围，不承载交互，所有元素设置 aria-hidden 且 pointer-events:none 避免影响表单与无障碍阅读 -->
    <div class="login-bg" aria-hidden="true">
      <span class="login-bg-orb login-bg-orb--cyan"></span>
      <span class="login-bg-orb login-bg-orb--indigo"></span>
      <span class="login-bg-orb login-bg-orb--teal"></span>
      <span class="login-bg-ring login-bg-ring--large"></span>
      <span class="login-bg-ring login-bg-ring--small"></span>
      <span class="login-bg-grid"></span>
      <span class="login-bg-vignette"></span>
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
/* 登录页根容器：深空蓝紫渐变打底，叠加多层径向光晕营造极光氛围；overflow:hidden 裁切外围光斑避免产生页面横向滚动 */
.login-page {
  position: relative;
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background:
    radial-gradient(120% 85% at 50% 0%, #1b2f63 0%, rgba(11, 21, 51, 0.96) 40%, #060a18 100%),
    radial-gradient(circle at 88% 86%, rgba(217, 70, 239, 0.16), transparent 46%),
    #060a18;
  padding: 24px;
  box-sizing: border-box;
  overflow: hidden;
  isolation: isolate;
}
/* 背景装饰容器：固定在根容器内部最底层，不拦截鼠标事件，避免与登录表单/主题工具按钮抢层级 */
.login-bg {
  position: absolute;
  inset: 0;
  z-index: 0;
  overflow: hidden;
  pointer-events: none;
}
/* 星点层：在极光之间分散少量微弱星点，增加纵深；使用伪元素绘制，不增加额外 DOM */
.login-bg::before {
  content: '';
  position: absolute;
  inset: 0;
  background-image:
    radial-gradient(1.6px 1.6px at 12% 22%, rgba(255, 255, 255, 0.72), transparent 100%),
    radial-gradient(1.4px 1.4px at 28% 12%, rgba(186, 230, 253, 0.6), transparent 100%),
    radial-gradient(1.2px 1.2px at 76% 18%, rgba(255, 255, 255, 0.58), transparent 100%),
    radial-gradient(1.8px 1.8px at 88% 34%, rgba(196, 181, 253, 0.62), transparent 100%),
    radial-gradient(1.2px 1.2px at 42% 74%, rgba(255, 255, 255, 0.54), transparent 100%),
    radial-gradient(1.5px 1.5px at 68% 82%, rgba(153, 246, 228, 0.55), transparent 100%),
    radial-gradient(1.1px 1.1px at 18% 66%, rgba(255, 255, 255, 0.42), transparent 100%);
  opacity: 0.7;
}
/* 极光光晕通用样式：使用径向渐变模拟柔焦光球，避免大面积 filter:blur 消耗手机 GPU */
.login-bg-orb {
  position: absolute;
  border-radius: 50%;
  will-change: transform;
  animation: login-orb-drift 24s ease-in-out infinite alternate;
}
/* 左上青蓝色光晕：主视觉光源，向登录卡片左上方投射冷色辉光 */
.login-bg-orb--cyan {
  top: -16%;
  left: -10%;
  /* 使用 clamp 保证窄屏下光晕仍有足够直径可见，宽屏时由最大值限制避免铺满整个屏幕 */
  width: clamp(360px, 54vw, 680px);
  aspect-ratio: 1;
  background: radial-gradient(circle, rgba(56, 189, 248, 0.42) 0%, rgba(59, 130, 246, 0.22) 36%, rgba(37, 99, 235, 0) 70%);
}
/* 右上靛紫色光晕：与左上青光形成冷暖过渡，平衡画面右侧留白 */
.login-bg-orb--indigo {
  top: -20%;
  right: -14%;
  width: clamp(400px, 58vw, 760px);
  aspect-ratio: 1;
  background: radial-gradient(circle, rgba(129, 140, 248, 0.36) 0%, rgba(99, 102, 241, 0.2) 38%, rgba(79, 70, 229, 0) 72%);
  animation-duration: 30s;
  animation-delay: -8s;
}
/* 左下青绿色光晕：照亮底部边缘，与右下淡紫背景共同承托中央登录卡片 */
.login-bg-orb--teal {
  bottom: -24%;
  left: 2%;
  width: clamp(340px, 48vw, 620px);
  aspect-ratio: 1;
  background: radial-gradient(circle, rgba(45, 212, 191, 0.3) 0%, rgba(14, 165, 233, 0.16) 40%, rgba(8, 145, 178, 0) 72%);
  animation-duration: 28s;
  animation-delay: -14s;
}
/* 装饰轨道环：极细半透明圆环模拟星轨，用大圆角与极低对比度避免抢走登录表单焦点 */
.login-bg-ring {
  position: absolute;
  border-radius: 50%;
  border: 1px solid rgba(148, 197, 255, 0.14);
  box-shadow: 0 0 0 1px rgba(148, 197, 255, 0.04), inset 0 0 60px rgba(59, 130, 246, 0.06);
}
.login-bg-ring--large {
  top: 50%;
  right: -220px;
  width: 680px;
  height: 680px;
  transform: translateY(-50%);
  box-shadow:
    0 0 0 72px rgba(99, 102, 241, 0.035),
    0 0 0 144px rgba(56, 189, 248, 0.022),
    inset 0 0 80px rgba(59, 130, 246, 0.07);
}
.login-bg-ring--small {
  top: 16%;
  left: -120px;
  width: 320px;
  height: 320px;
  border-color: rgba(165, 180, 252, 0.12);
  box-shadow: 0 0 0 44px rgba(129, 140, 248, 0.028);
}
/* 网格层：淡蓝细网格通过径向遮罩向四周渐隐，提供科技感又不干扰文字阅读 */
.login-bg-grid {
  position: absolute;
  inset: 0;
  background-image:
    linear-gradient(rgba(148, 197, 255, 0.055) 1px, transparent 1px),
    linear-gradient(90deg, rgba(148, 197, 255, 0.055) 1px, transparent 1px);
  background-size: 64px 64px;
  -webkit-mask-image: radial-gradient(ellipse 78% 72% at 50% 46%, #000 18%, transparent 78%);
  mask-image: radial-gradient(ellipse 78% 72% at 50% 46%, #000 18%, transparent 78%);
}
/* 暗角层：压暗四周边缘并柔化底部，使视觉焦点自然汇聚到中央登录卡片 */
.login-bg-vignette {
  position: absolute;
  inset: 0;
  background: radial-gradient(ellipse 72% 64% at 50% 46%, transparent 40%, rgba(2, 6, 18, 0.55) 100%);
}
/* 光晕缓慢漂移关键帧：仅位移和轻微缩放，使用 transform 触发合成层，低开销 */
@keyframes login-orb-drift {
  0% {
    transform: translate3d(0, 0, 0) scale(1);
  }
  100% {
    transform: translate3d(4%, 5%, 0) scale(1.08);
  }
}
/* 系统减弱动态效果时停止漂移动画，保持静态背景美观且不引起不适 */
@media (prefers-reduced-motion: reduce) {
  .login-bg-orb {
    animation: none;
  }
}
/* 手机端背景适配：缩小格网间距、隐藏左侧小轨道环，避免小屏装饰元素过密 */
@media (max-width: 768px) {
  .login-bg-grid {
    background-size: 44px 44px;
  }
  .login-bg-ring--large {
    right: -180px;
    width: 480px;
    height: 480px;
  }
  .login-bg-ring--small {
    display: none;
  }
  .login-bg-orb--indigo {
    right: -28%;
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
