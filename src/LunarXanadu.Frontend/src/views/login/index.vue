<!--
  登录页（login/index.vue）
  业务定位：系统统一认证入口，支持账号密码（可选图形验证码）、GitHub/Gitee 等 OAuth2 第三方登录、
  微信 Mock 登录、LDAP/AD 域账号登录以及二维码扫码登录。
  交互流程：账号密码表单校验后调用 userStore.login，若返回密码过期则写入本地强制改密标记并按 redirect 站内回跳；
  第三方登录获取授权地址后整页跳转；扫码登录创建票据生成二维码并每 2 秒轮询确认状态，确认后写入令牌关闭弹窗并跳转。
  页面右上角提供中英文切换与明暗主题切换，卸载时停止扫码轮询。
  视觉背景：参考 GitHub 高质量动态渐变项目（ShaderGradient 的流动网格渐变、WebGL Fluid Simulation 的指针流体扰动、
          soybean-admin / pure-admin 的清爽品牌登录页），使用 WebGL 片元着色器实时绘制多层噪声域扭曲的丝绸渐变、
          光带高光、暗角、胶片颗粒以及鼠标涡旋/涟漪特效；亮暗主题自动切换配色，支持手机端像素预算与
          prefers-reduced-motion 静态降级，WebGL 不可用时展示 CSS 兜底渐变，不引入外部图片；
          登录卡片与输入框统一为半透明磨砂玻璃面板、柔和描边、品牌渐变主按钮与次级磨砂按钮，保持登录表单结构与交互逻辑不变。
-->
<template>
  <div class="login-page">
    <!-- 背景特效层：WebGL 实时着色器绘制流动丝绸渐变与鼠标涟漪，仅负责视觉氛围，aria-hidden 且不拦截交互 -->
    <div class="login-bg" aria-hidden="true">
      <canvas ref="shaderCanvasRef" class="login-bg-canvas"></canvas>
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
        <!-- 登录主按钮：沿用原有表单提交行为，新增 login-submit-btn 类名用于匹配整体流体背景的渐变与光影样式 -->
        <a-button type="primary" html-type="submit" size="large" block :loading="loading" class="login-submit-btn">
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
// 背景 WebGL 着色器画布引用：用于绘制流动丝绸渐变、光带高光、颗粒与鼠标涡旋涟漪特效。
const shaderCanvasRef = ref(null);
// 着色器特效清理函数：保存取消动画帧、移除事件监听、断开观察器与释放 WebGL 上下文的收尾逻辑，离开登录页时调用防止泄漏。
let disposeShaderEffect = null;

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
      message.warning('密码已过期或需要首次修改，请及时修改密码');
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

/**
 * 初始化登录页 WebGL 实时着色器背景。
 * 视觉参考 GitHub 高质量动态渐变项目（ShaderGradient 的流动网格渐变、WebGL Fluid Simulation 的指针扰动与流体感）：
 * 1. 使用全屏三角形在片元着色器内叠加多层分形噪声 fbm 与域扭曲，形成持续流动的丝绸状品牌渐变色带；
 * 2. 叠加细光带、亮部高光、暗角与胶片颗粒，避免大面积渐变出现色带且提升质感；
 * 3. 鼠标移动时产生局部旋转流场扰动、聚光与扩散涟漪，离开后画面平滑回归自然流动；
 * 4. 通过 html[data-theme] 监听亮暗主题变化并更新着色器颜色、颗粒与暗角强度；
 * 5. 渲染分辨率按设备像素比与像素预算自适应降采样并在 CSS 层面平滑放大，帧率节流至约 30 帧降低 GPU 占用；
 * 6. 系统开启 prefers-reduced-motion 时仅绘制静态一帧；WebGL 不可用或着色器编译失败时保留 CSS 兜底渐变不报错。
 * @returns {() => void} 清理函数：取消动画帧、断开尺寸与主题监听、释放 WebGL 上下文
 */
function setupShaderBackground() {
  const canvas = shaderCanvasRef.value;
  if (!canvas || typeof window === 'undefined') return null;
  const pageEl = canvas.closest('.login-page');
  if (!pageEl) return null;

  let gl = null;
  try {
    gl = canvas.getContext('webgl', {
      alpha: false,
      antialias: false,
      depth: false,
      stencil: false,
      powerPreference: 'high-performance',
    });
  } catch {
    gl = null;
  }
  if (!gl) return null;

  // 顶点着色器：直接输出覆盖整个视口的大三角形，省去额外顶点索引与缓冲管理
  const vertexSource = `
    attribute vec2 aPosition;
    void main() {
      gl_Position = vec4(aPosition, 0.0, 1.0);
    }
  `;

  // 片元着色器：多层噪声域扭曲生成流动丝绸渐变，结合鼠标局部涡旋、涟漪、暗角与颗粒
  const fragmentSource = `
    #ifdef GL_FRAGMENT_PRECISION_HIGH
      precision highp float;
    #else
      precision mediump float;
    #endif

    uniform vec2 uResolution;
    uniform float uTime;
    uniform vec2 uPointer;
    uniform float uPointerActive;
    uniform float uDark;
    uniform float uGrain;
    uniform float uVignette;
    uniform vec3 uBase;
    uniform vec3 uC1;
    uniform vec3 uC2;
    uniform vec3 uC3;
    uniform vec3 uC4;

    // 二维哈希函数：根据像素坐标生成稳定伪随机值，用于噪声与颗粒
    float hash(vec2 p) {
      p = fract(p * vec2(123.34, 456.21));
      p += dot(p, p + 45.32);
      return fract(p.x * p.y);
    }

    // 二维值噪声：在整数网格间做平滑插值，作为分形噪声的基础层
    float noise(vec2 p) {
      vec2 i = floor(p);
      vec2 f = fract(p);
      vec2 u = f * f * (3.0 - 2.0 * f);
      return mix(
        mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
        mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x),
        u.y
      );
    }

    // 分形布朗运动：叠加 4 层旋转噪声，得到自然流畅的云雾状流场
    float fbm(vec2 p) {
      float value = 0.0;
      float amplitude = 0.5;
      mat2 rotate = mat2(0.8, 0.6, -0.6, 0.8);
      for (int i = 0; i < 4; i++) {
        value += amplitude * noise(p);
        p = rotate * p * 2.03 + 11.7;
        amplitude *= 0.5;
      }
      return value;
    }

    void main() {
      vec2 uv = gl_FragCoord.xy / uResolution.xy;
      vec2 p = (gl_FragCoord.xy - 0.5 * uResolution.xy) / min(uResolution.x, uResolution.y);
      float aspect = uResolution.x / max(uResolution.y, 1.0);
      float t = uTime;

      // 鼠标归一化坐标映射到与画面等比的平面坐标，并计算指针影响力衰减
      vec2 pointer = (uPointer - 0.5) * vec2(aspect, 1.0);
      float pointerDistance = distance(p, pointer);
      float influence = uPointerActive * exp(-pointerDistance * 2.6);

      // 以画面中心建立缓慢流动的采样坐标，指针附近产生旋转涡旋与轻微收缩，形成流体被拨动的感觉
      vec2 flowBase = p * vec2(1.25, 1.08);
      vec2 relative = flowBase - pointer;
      float swirlAngle = influence * 2.6;
      mat2 swirl = mat2(cos(swirlAngle), -sin(swirlAngle), sin(swirlAngle), cos(swirlAngle));
      vec2 flow = mix(flowBase, pointer + swirl * relative, influence * 0.75);
      flow += vec2(t * 0.075, -t * 0.055);

      // 三次域扭曲：让色带边界产生丝绸褶皱般的自然弯曲
      float n1 = fbm(flow);
      float n2 = fbm(flow * 1.35 + vec2(n1 * 1.7, 2.7) + vec2(t * 0.06, 0.0));
      float n3 = fbm(flow * 0.86 + vec2(-n2 * 1.8, n1 * 1.45) - vec2(0.0, t * 0.05));
      float n4 = fbm(flow * 1.85 + vec2(n2 * 0.8, n3 * 0.95) + vec2(t * 0.08, -t * 0.06));

      // 四层品牌色按噪声权重平滑混合，形成蓝、紫、青、粉过渡的流动网格渐变
      vec3 col = uBase;
      col = mix(col, uC1, smoothstep(0.18, 0.85, n1) * 0.9);
      col = mix(col, uC2, smoothstep(0.26, 0.9, n2) * 0.84);
      col = mix(col, uC3, smoothstep(0.4, 0.95, n3) * 0.68);
      col = mix(col, uC4, smoothstep(0.52, 0.97, n4) * 0.4);

      // 丝绸高光带与细亮纹：沿扭曲坐标周期性起伏，模拟表面反光与玻璃质感
      float ribbonPhase = (p.x * 1.25 + p.y * 0.9 + n2 * 2.3 + t * 0.16) * 3.14159;
      float ribbon = smoothstep(0.35, 0.96, 0.5 + 0.5 * sin(ribbonPhase));
      float finePhase = (p.x * 2.5 - p.y * 1.5 + n3 * 2.7 - t * 0.13) * 3.14159;
      float fineRibbon = smoothstep(0.78, 1.0, 0.5 + 0.5 * sin(finePhase));
      if (uDark > 0.5) {
        // 暗色主题：叠加冷色丝绸光带与亮部细线，提升深空中的通透感
        col += ribbon * uC3 * 0.18;
        col += ribbon * vec3(0.10, 0.14, 0.22) * 0.42;
        col += fineRibbon * vec3(0.62, 0.8, 1.0) * 0.12;
      } else {
        // 亮色主题：叠加柔和白色高光，让浅色渐变呈现珠光与丝绸层次
        col += ribbon * vec3(0.98, 0.99, 1.0) * 0.13;
        col += fineRibbon * vec3(1.0, 1.0, 1.0) * 0.1;
      }

      // 结构性明暗：轻微压暗流场低洼处，增强流动色带的体积感而非平面涂抹
      col *= 0.9 + 0.1 * smoothstep(0.18, 0.82, n1 + n2 * 0.5);

      // 鼠标聚光与扩散涟漪：指针中心提亮，外圈以衰减正弦波形成水波触感
      col += uC3 * exp(-pointerDistance * 3.4) * uPointerActive * (uDark > 0.5 ? 0.24 : 0.16);
      col += uC4 * exp(-pointerDistance * 6.0) * uPointerActive * 0.12;
      float ripple = sin(pointerDistance * 44.0 - uTime * 2.2) * exp(-pointerDistance * 7.2) * uPointerActive;
      col += vec3(ripple) * (uDark > 0.5 ? 0.05 : 0.03);

      // 暗角：亮色轻微收边保持通透，暗色加深四角聚焦中央登录卡片
      float radius = length(p);
      float vignette = smoothstep(0.92, 0.28, radius);
      col *= mix(1.0, 0.78 + 0.22 * vignette, uVignette);

      // 胶片颗粒：打散大面积平滑渐变，降低色带断层并使画面更有摄影质感
      float grain = hash(gl_FragCoord.xy * 0.78 + vec2(uTime * 13.0, uTime * 7.0));
      col += (grain - 0.5) * uGrain;

      gl_FragColor = vec4(clamp(col, 0.0, 1.0), 1.0);
    }
  `;

  /**
   * 编译单个 WebGL 着色器并返回对象；编译失败时清理并返回 null 走 CSS 兜底。
   * @param {number} type 着色器类型（gl.VERTEX_SHADER / gl.FRAGMENT_SHADER）
   * @param {string} source 着色器源码
   * @returns {WebGLShader|null} 编译后的着色器
   */
  function compileShader(type, source) {
    const shader = gl.createShader(type);
    if (!shader) return null;
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) {
      gl.deleteShader(shader);
      return null;
    }
    return shader;
  }

  const vertexShader = compileShader(gl.VERTEX_SHADER, vertexSource);
  const fragmentShader = compileShader(gl.FRAGMENT_SHADER, fragmentSource);
  if (!vertexShader || !fragmentShader) {
    if (vertexShader) gl.deleteShader(vertexShader);
    if (fragmentShader) gl.deleteShader(fragmentShader);
    return null;
  }

  const program = gl.createProgram();
  if (!program) return null;
  gl.attachShader(program, vertexShader);
  gl.attachShader(program, fragmentShader);
  gl.linkProgram(program);
  gl.deleteShader(vertexShader);
  gl.deleteShader(fragmentShader);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
    gl.deleteProgram(program);
    return null;
  }
  gl.useProgram(program);

  // 全屏大三角形顶点缓冲：(-1,-1) (3,-1) (-1,3) 覆盖整个裁剪空间，性能优于四边形分解
  const vertexBuffer = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, vertexBuffer);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  const positionLocation = gl.getAttribLocation(program, 'aPosition');
  gl.enableVertexAttribArray(positionLocation);
  gl.vertexAttribPointer(positionLocation, 2, gl.FLOAT, false, 0, 0);

  // 获取全部着色器 uniform 地址，绘制帧时直接复用避免重复查询
  const uniforms = {
    resolution: gl.getUniformLocation(program, 'uResolution'),
    time: gl.getUniformLocation(program, 'uTime'),
    pointer: gl.getUniformLocation(program, 'uPointer'),
    pointerActive: gl.getUniformLocation(program, 'uPointerActive'),
    dark: gl.getUniformLocation(program, 'uDark'),
    grain: gl.getUniformLocation(program, 'uGrain'),
    vignette: gl.getUniformLocation(program, 'uVignette'),
    base: gl.getUniformLocation(program, 'uBase'),
    c1: gl.getUniformLocation(program, 'uC1'),
    c2: gl.getUniformLocation(program, 'uC2'),
    c3: gl.getUniformLocation(program, 'uC3'),
    c4: gl.getUniformLocation(program, 'uC4'),
  };

  /**
   * 将 CSS 十六进制颜色（#rgb/#rrggbb）解析为 0~1 的归一化 RGB 数组，供着色器 uniform3f 使用。
   * @param {string} raw 原始颜色字符串
   * @param {number[]} fallback 解析失败时的兜底 RGB 数组
   * @returns {number[]} 归一化 RGB 数组
   */
  function parseHexColor(raw, fallback) {
    const hex = String(raw || '').trim().replace('#', '');
    if (hex.length === 3) {
      const r = parseInt(hex[0] + hex[0], 16);
      const g = parseInt(hex[1] + hex[1], 16);
      const b = parseInt(hex[2] + hex[2], 16);
      if ([r, g, b].every((v) => Number.isFinite(v))) return [r / 255, g / 255, b / 255];
      return fallback;
    }
    if (hex.length === 6) {
      const value = parseInt(hex, 16);
      if (Number.isFinite(value)) return [((value >> 16) & 255) / 255, ((value >> 8) & 255) / 255, (value & 255) / 255];
    }
    return fallback;
  }

  // 主题配色与颗粒/暗角参数：从登录页 CSS 变量读取，便于文档与样式集中调整
  let themeState = {
    base: [0.956, 0.969, 1.0],
    c1: [0.31, 0.486, 1.0],
    c2: [0.545, 0.357, 0.965],
    c3: [0.133, 0.827, 0.933],
    c4: [0.957, 0.447, 0.714],
    grain: 0.03,
    vignette: 0.42,
    dark: 0,
  };
  let width = 0;
  let height = 0;
  let rafId = 0;
  let lastDrawAt = 0;
  let elapsed = 0;
  let lastFrameAt = performance.now();
  let resizeObserver = null;
  const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
  const pointerTarget = { x: 0.5, y: 0.5, active: 0 };
  const pointer = { x: 0.5, y: 0.5, active: 0 };

  /**
   * 从登录页 CSS 变量读取当前主题的着色器配色、颗粒与暗角强度并写入 uniform。
   */
  function updateTheme() {
    const styles = getComputedStyle(pageEl);
    const read = (name, fallback) => styles.getPropertyValue(name).trim() || fallback;
    const isDark = document.documentElement.dataset.theme === 'dark';
    themeState = {
      base: parseHexColor(read('--login-shader-base', '#f4f7ff'), [0.956, 0.969, 1.0]),
      c1: parseHexColor(read('--login-shader-c1', '#4f7cff'), [0.31, 0.486, 1.0]),
      c2: parseHexColor(read('--login-shader-c2', '#8b5cf6'), [0.545, 0.357, 0.965]),
      c3: parseHexColor(read('--login-shader-c3', '#22d3ee'), [0.133, 0.827, 0.933]),
      c4: parseHexColor(read('--login-shader-c4', '#f472b6'), [0.957, 0.447, 0.714]),
      grain: Number(read('--login-shader-grain', isDark ? '0.045' : '0.028')) || 0.028,
      vignette: Number(read('--login-shader-vignette', isDark ? '0.7' : '0.42')) || 0.42,
      dark: isDark ? 1 : 0,
    };
    gl.uniform3fv(uniforms.base, themeState.base);
    gl.uniform3fv(uniforms.c1, themeState.c1);
    gl.uniform3fv(uniforms.c2, themeState.c2);
    gl.uniform3fv(uniforms.c3, themeState.c3);
    gl.uniform3fv(uniforms.c4, themeState.c4);
    gl.uniform1f(uniforms.grain, themeState.grain);
    gl.uniform1f(uniforms.vignette, themeState.vignette);
    gl.uniform1f(uniforms.dark, themeState.dark);
  }

  /**
   * 根据登录页尺寸与像素预算调整 WebGL 画布分辨率：低分辨率渲染后由浏览器平滑放大，
   * 在保持渐变与颗粒观感的同时把片元计算量限制在移动端与高分屏可承受范围内。
   */
  function handleResize() {
    const rect = pageEl.getBoundingClientRect();
    const cssWidth = Math.max(1, rect.width);
    const cssHeight = Math.max(1, rect.height);
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    // 像素预算：桌面约 82 万像素、手机约 42 万像素，确保 4 层 fbm 仍有流畅帧率
    const pixelBudget = cssWidth < 768 ? 420000 : 820000;
    let scale = Math.min(dpr, 1.25);
    const rawPixels = cssWidth * cssHeight * scale * scale;
    if (rawPixels > pixelBudget) scale *= Math.sqrt(pixelBudget / rawPixels);
    const renderWidth = Math.max(1, Math.round(cssWidth * scale));
    const renderHeight = Math.max(1, Math.round(cssHeight * scale));
    width = renderWidth;
    height = renderHeight;
    if (canvas.width !== renderWidth || canvas.height !== renderHeight) {
      canvas.width = renderWidth;
      canvas.height = renderHeight;
      gl.viewport(0, 0, renderWidth, renderHeight);
      gl.uniform2f(uniforms.resolution, renderWidth, renderHeight);
    }
    drawFrame(false);
  }

  /**
   * 绘制一帧着色器画面并同步当前时间、指针与配色 uniform。
   * @param {boolean} advance 是否推进时间与指针平滑插值；减弱动态模式传 false 保持静态画面
   */
  function drawFrame(advance) {
    if (!width || !height) return;
    if (advance) {
      elapsed += 0.016 * 1.25;
      // 指针坐标与激活状态做指数平滑，避免鼠标快速移动时流场跳变
      pointer.x += (pointerTarget.x - pointer.x) * 0.07;
      pointer.y += (pointerTarget.y - pointer.y) * 0.07;
      pointer.active += (pointerTarget.active - pointer.active) * 0.06;
    }
    gl.uniform1f(uniforms.time, elapsed);
    gl.uniform2f(uniforms.pointer, pointer.x, pointer.y);
    gl.uniform1f(uniforms.pointerActive, pointer.active);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }

  /**
   * 动画循环：约 30 帧节流绘制，减少高分屏下连续片元计算带来的 GPU 发热与耗电。
   * @param {number} now 当前高精度时间戳
   */
  function frame(now) {
    rafId = window.requestAnimationFrame(frame);
    if (now - lastDrawAt < 1000 / 30) return;
    lastDrawAt = now;
    drawFrame(true);
  }

  /**
   * 指针移动：将屏幕坐标转换为着色器左下角为原点的归一化坐标，并激活鼠标涡旋与涟漪。
   * @param {PointerEvent} event 指针事件
   */
  function handlePointerMove(event) {
    const rect = pageEl.getBoundingClientRect();
    if (!rect.width || !rect.height) return;
    pointerTarget.x = Math.max(0, Math.min(1, (event.clientX - rect.left) / rect.width));
    pointerTarget.y = Math.max(0, Math.min(1, 1 - (event.clientY - rect.top) / rect.height));
    pointerTarget.active = 1;
  }
  /**
   * 指针离开：关闭鼠标涡旋与涟漪，让渐变回到自然流动状态。
   */
  function handlePointerLeave() {
    pointerTarget.active = 0;
  }
  /**
   * 系统减弱动态偏好变化：开启时停止动画帧并静态绘制一帧，关闭时重启循环并重置时间基准。
   * @param {MediaQueryListEvent} event 媒体查询变化事件
   */
  function handleMotionChange(event) {
    if (event.matches) {
      if (rafId) window.cancelAnimationFrame(rafId);
      rafId = 0;
      drawFrame(false);
    } else if (!rafId) {
      lastFrameAt = performance.now();
      lastDrawAt = 0;
      rafId = window.requestAnimationFrame(frame);
    }
  }

  updateTheme();
  handleResize();
  if (typeof ResizeObserver !== 'undefined') {
    resizeObserver = new ResizeObserver(handleResize);
    resizeObserver.observe(pageEl);
  } else {
    window.addEventListener('resize', handleResize);
  }
  // 监听根元素 data-theme 切换：同步更新着色器配色并重绘当前帧
  const themeObserver = new MutationObserver(() => {
    updateTheme();
    drawFrame(false);
  });
  themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
  pageEl.addEventListener('pointermove', handlePointerMove, { passive: true });
  pageEl.addEventListener('pointerleave', handlePointerLeave, { passive: true });
  if (typeof reduceMotion.addEventListener === 'function') {
    reduceMotion.addEventListener('change', handleMotionChange);
  }
  if (!reduceMotion.matches) {
    rafId = window.requestAnimationFrame(frame);
  } else {
    drawFrame(false);
  }

  // 返回统一清理函数：停止动画、断开观察器、移除事件、释放 GL 程序与上下文
  return () => {
    if (rafId) window.cancelAnimationFrame(rafId);
    rafId = 0;
    if (resizeObserver) {
      resizeObserver.disconnect();
      resizeObserver = null;
    } else {
      window.removeEventListener('resize', handleResize);
    }
    themeObserver.disconnect();
    pageEl.removeEventListener('pointermove', handlePointerMove);
    pageEl.removeEventListener('pointerleave', handlePointerLeave);
    if (typeof reduceMotion.removeEventListener === 'function') {
      reduceMotion.removeEventListener('change', handleMotionChange);
    }
    gl.deleteBuffer(vertexBuffer);
    gl.deleteProgram(program);
    const loseContext = gl.getExtension('WEBGL_lose_context');
    if (loseContext) loseContext.loseContext();
    canvas.width = 0;
    canvas.height = 0;
  };
}

onMounted(() => {
  // 首屏加载当前租户公开品牌配置（Logo/品牌名称/副标题），并并行初始化验证码与扩展登录配置。
  brandingStore.load(true);
  restoreRememberedCredentials();
  loadCaptcha();
  loadOAuthProviders();
  loadWechatConfig();
  loadLdapConfig();
  // 启动登录背景 WebGL 流动丝绸渐变与鼠标涡旋涟漪特效，返回的清理函数在页面卸载时统一执行
  disposeShaderEffect = setupShaderBackground();
});
// 离开登录页时停止扫码轮询并回收着色器特效资源，防止定时器、动画帧、事件监听与 WebGL 上下文泄漏。
onUnmounted(() => {
  stopQrPolling();
  if (disposeShaderEffect) {
    disposeShaderEffect();
    disposeShaderEffect = null;
  }
});
</script>

<style scoped>
/* 登录页根容器：默认使用品牌淡彩兜底渐变（WebGL 初始化前与不可用时展示），
   通过 CSS 变量同时提供着色器配色与明暗主题覆盖，保持登录卡片与输入框样式不变 */
.login-page {
  /* 着色器五色配色：基底 + 蓝/紫/青/粉四层流动色带（亮色主题为通透珠光色系） */
  --login-shader-base: #f4f7ff;
  --login-shader-c1: #4f7cff;
  --login-shader-c2: #8b5cf6;
  --login-shader-c3: #22d3ee;
  --login-shader-c4: #f472b6;
  --login-shader-grain: 0.028;
  --login-shader-vignette: 0.42;
  /* 右上角工具按钮颜色与悬浮底色：亮色背景下用深色图标保证可读 */
  --login-tools-color: #334155;
  --login-tool-hover-bg: rgba(22, 119, 255, 0.08);
  position: relative;
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  /* 兜底静态渐变：与着色器主色调保持一致，WebGL 就绪后由画布覆盖 */
  background:
    radial-gradient(70% 65% at 14% 18%, rgba(79, 124, 255, 0.55), transparent 66%),
    radial-gradient(64% 62% at 86% 16%, rgba(139, 92, 246, 0.5), transparent 66%),
    radial-gradient(72% 66% at 82% 88%, rgba(34, 211, 238, 0.45), transparent 68%),
    radial-gradient(58% 58% at 16% 86%, rgba(244, 114, 182, 0.35), transparent 68%),
    linear-gradient(135deg, #f4f7ff 0%, #e9f0ff 48%, #f1e9ff 100%);
  padding: 24px;
  box-sizing: border-box;
  overflow: hidden;
  isolation: isolate;
  transition: background 0.3s ease;
}
/* 暗色主题配色覆盖：深空蓝底 + 高饱和电光蓝/紫/青/玫红流动光带，颗粒与暗角略增强 */
:global(html[data-theme='dark'] .login-page) {
  --login-shader-base: #070b1c;
  --login-shader-c1: #2563eb;
  --login-shader-c2: #7c3aed;
  --login-shader-c3: #06b6d4;
  --login-shader-c4: #db2777;
  --login-shader-grain: 0.045;
  --login-shader-vignette: 0.72;
  --login-tools-color: rgba(255, 255, 255, 0.88);
  --login-tool-hover-bg: rgba(255, 255, 255, 0.1);
  background:
    radial-gradient(70% 65% at 14% 18%, rgba(37, 99, 235, 0.55), transparent 66%),
    radial-gradient(64% 62% at 86% 16%, rgba(124, 58, 237, 0.5), transparent 66%),
    radial-gradient(72% 66% at 82% 88%, rgba(6, 182, 212, 0.38), transparent 68%),
    radial-gradient(58% 58% at 16% 86%, rgba(219, 39, 119, 0.3), transparent 68%),
    linear-gradient(135deg, #070b1c 0%, #0c1535 50%, #17113a 100%);
}
/* 背景特效容器：固定在根容器内部最底层，不拦截鼠标事件，避免与登录表单/主题工具按钮抢层级 */
.login-bg {
  position: absolute;
  inset: 0;
  z-index: 0;
  overflow: hidden;
  pointer-events: none;
}
/* WebGL 着色器画布：按设备像素比与像素预算降采样绘制，由浏览器平滑放大铺满视口 */
.login-bg-canvas {
  display: block;
  width: 100%;
  height: 100%;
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
  /* 登录卡片配色变量：亮色采用半透明磨砂玻璃面板，让 WebGL 流体背景透过卡片形成柔和色彩呼应 */
  --login-card-bg: linear-gradient(145deg, rgba(255, 255, 255, 0.84), rgba(255, 255, 255, 0.64));
  --login-card-border: rgba(255, 255, 255, 0.82);
  --login-card-shadow:
    0 28px 70px rgba(42, 78, 170, 0.22),
    0 2px 8px rgba(42, 78, 170, 0.08),
    inset 0 1px 0 rgba(255, 255, 255, 0.9);
  --login-title-color: #0f172a;
  --login-muted-color: rgba(51, 65, 85, 0.7);
  --login-label-color: #334155;
  --login-accent-text: var(--lx-primary, #1677ff);
  /* 输入框配色变量：半透明珠光底与柔和描边，使输入框自然融入玻璃卡片 */
  --login-field-bg: rgba(255, 255, 255, 0.62);
  --login-field-bg-focus: rgba(255, 255, 255, 0.92);
  --login-field-border: rgba(148, 163, 184, 0.36);
  --login-field-border-hover: rgba(79, 124, 255, 0.55);
  --login-field-shadow-focus: 0 0 0 3px rgba(79, 124, 255, 0.16);
  --login-field-icon: #64748b;
  --login-field-placeholder: rgba(100, 116, 139, 0.62);
  /* 第三方登录等次级按钮配色：更轻的磨砂按钮，避免与渐变主按钮抢视觉焦点 */
  --login-secondary-bg: rgba(255, 255, 255, 0.45);
  --login-secondary-border: rgba(255, 255, 255, 0.72);
  --login-secondary-hover-bg: rgba(255, 255, 255, 0.72);
  width: 400px;
  max-width: 100%;
  padding: 34px 32px 26px;
  border-radius: 24px;
  background: var(--login-card-bg);
  /* 通过 backdrop-filter 模糊卡片后的流体渐变，形成与背景融合的磨砂玻璃质感 */
  -webkit-backdrop-filter: blur(26px) saturate(145%);
  backdrop-filter: blur(26px) saturate(145%);
  border: 1px solid var(--login-card-border);
  color: var(--lx-text);
  box-shadow: var(--login-card-shadow);
  position: relative;
  z-index: 1;
  transition: background 0.3s ease, border-color 0.3s ease, box-shadow 0.3s ease;
}
/* 暗色主题登录卡片：深色半透明玻璃配淡蓝描边，与深空流动渐变保持同一色系 */
:global(html[data-theme='dark'] .login-card) {
  --login-card-bg: linear-gradient(145deg, rgba(18, 27, 56, 0.74), rgba(8, 13, 30, 0.6));
  --login-card-border: rgba(148, 197, 255, 0.2);
  --login-card-shadow:
    0 32px 84px rgba(0, 0, 0, 0.55),
    0 0 0 1px rgba(148, 197, 255, 0.06),
    inset 0 1px 0 rgba(255, 255, 255, 0.09);
  --login-title-color: rgba(255, 255, 255, 0.94);
  --login-muted-color: rgba(203, 213, 225, 0.62);
  --login-label-color: rgba(226, 232, 240, 0.86);
  --login-accent-text: #93c5fd;
  --login-field-bg: rgba(255, 255, 255, 0.06);
  --login-field-bg-focus: rgba(255, 255, 255, 0.1);
  --login-field-border: rgba(148, 163, 184, 0.22);
  --login-field-border-hover: rgba(125, 211, 252, 0.55);
  --login-field-shadow-focus: 0 0 0 3px rgba(56, 189, 248, 0.14);
  --login-field-icon: rgba(191, 219, 254, 0.75);
  --login-field-placeholder: rgba(148, 163, 184, 0.58);
  --login-secondary-bg: rgba(255, 255, 255, 0.06);
  --login-secondary-border: rgba(148, 197, 255, 0.16);
  --login-secondary-hover-bg: rgba(255, 255, 255, 0.12);
}
.login-header {
  text-align: center;
  margin-bottom: 24px;
}
.login-logo {
  width: 52px;
  height: 52px;
  margin: 0 auto 12px;
  border-radius: 16px;
  background: linear-gradient(135deg, var(--lx-primary, #1677ff) 0%, #6d5efc 58%, #a855f7 100%);
  color: #fff;
  font-size: 26px;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  border: 1px solid rgba(255, 255, 255, 0.36);
  box-shadow: 0 12px 28px rgba(79, 124, 255, 0.38), inset 0 1px 0 rgba(255, 255, 255, 0.35);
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
  font-weight: 700;
  letter-spacing: 0.2px;
  color: var(--login-title-color);
}
.login-header p {
  margin: 0;
  font-size: 13px;
  color: var(--login-muted-color);
}
.login-alert {
  margin-bottom: 16px;
}
/* 表单项与标签：统一圆角与字重，让 Ant Design 表单项与磨砂卡片风格一致 */
.login-card :deep(.ant-form-item) {
  margin-bottom: 18px;
}
.login-card :deep(.ant-form-item-label) {
  padding-bottom: 6px;
}
.login-card :deep(.ant-form-item-label > label) {
  height: auto;
  font-size: 13px;
  font-weight: 600;
  color: var(--login-label-color);
}
/* 输入框外壳与独立输入框：统一半透明底、圆角、柔和描边与聚焦光晕 */
.login-card :deep(.ant-input-affix-wrapper) {
  min-height: 44px;
  padding: 4px 14px;
  border-radius: 14px;
  background: var(--login-field-bg);
  border-color: var(--login-field-border);
  box-shadow: none;
  transition: background-color 0.2s ease, border-color 0.2s ease, box-shadow 0.2s ease;
}
.login-card :deep(.ant-form-item-control-input-content > .ant-input) {
  min-height: 44px;
  padding: 9px 14px;
  border-radius: 14px;
  background: var(--login-field-bg);
  border-color: var(--login-field-border);
  color: var(--login-title-color);
  font-size: 14px;
  box-shadow: none;
  transition: background-color 0.2s ease, border-color 0.2s ease, box-shadow 0.2s ease;
}
.login-card :deep(.ant-input-affix-wrapper .ant-input) {
  min-height: 0;
  padding: 0;
  border: 0;
  border-radius: 0;
  background: transparent;
  color: var(--login-title-color);
  font-size: 14px;
  box-shadow: none;
}
.login-card :deep(.ant-input-affix-wrapper:hover),
.login-card :deep(.ant-form-item-control-input-content > .ant-input:hover) {
  border-color: var(--login-field-border-hover);
  background: var(--login-field-bg-focus);
}
.login-card :deep(.ant-input-affix-wrapper-focused),
.login-card :deep(.ant-form-item-control-input-content > .ant-input:focus) {
  border-color: var(--lx-primary, #1677ff);
  background: var(--login-field-bg-focus);
  box-shadow: var(--login-field-shadow-focus);
}
.login-card :deep(.ant-input::placeholder) {
  color: var(--login-field-placeholder);
}
.login-card :deep(.ant-input-prefix) {
  margin-inline-end: 10px;
  color: var(--login-field-icon);
  font-size: 16px;
}
.login-card :deep(.ant-input-password-icon),
.login-card :deep(.ant-input-clear-icon) {
  color: var(--login-field-icon);
}
.login-card :deep(.ant-form-item-has-error .ant-input-affix-wrapper),
.login-card :deep(.ant-form-item-has-error .ant-input) {
  border-color: #ff6b6b;
  box-shadow: 0 0 0 3px rgba(255, 77, 79, 0.12);
}
/* 记住密码行：左侧复选框，右侧说明文字在窄屏下自动换行且保持紧凑 */
.login-remember-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  margin: -6px 0 14px;
}
.login-remember-row :deep(.ant-checkbox-wrapper) {
  color: var(--login-label-color);
  font-size: 13px;
}
/* 记住密码复选框：与输入框保持同一半透明底与圆角描边，避免暗色主题下默认黑色方块与玻璃卡片割裂 */
.login-remember-row :deep(.ant-checkbox-inner) {
  width: 16px;
  height: 16px;
  border-radius: 5px;
  background: var(--login-field-bg);
  border-color: var(--login-field-border);
}
.login-remember-row :deep(.ant-checkbox:hover .ant-checkbox-inner) {
  border-color: var(--login-field-border-hover);
}
.login-remember-row :deep(.ant-checkbox-checked .ant-checkbox-inner) {
  background: var(--lx-primary, #1677ff);
  border-color: var(--lx-primary, #1677ff);
}
.login-remember-row :deep(.ant-checkbox-input:focus-visible + .ant-checkbox-inner) {
  box-shadow: var(--login-field-shadow-focus);
}
.login-remember-tip {
  flex: 1;
  text-align: right;
  font-size: 11px;
  line-height: 1.35;
  color: var(--login-muted-color);
}
/* 主登录按钮：使用与背景一致的蓝紫渐变与柔光阴影，形成卡片内的视觉焦点 */
.login-card :deep(.login-submit-btn.ant-btn-primary) {
  height: 46px;
  border: none;
  border-radius: 14px;
  font-size: 15px;
  font-weight: 600;
  letter-spacing: 1px;
  background: linear-gradient(135deg, #2563eb 0%, #4f7cff 46%, #7c5cff 100%);
  box-shadow:
    0 12px 28px rgba(79, 124, 255, 0.34),
    inset 0 1px 0 rgba(255, 255, 255, 0.3);
  transition: transform 0.18s ease, box-shadow 0.18s ease, filter 0.18s ease;
}
.login-card :deep(.login-submit-btn.ant-btn-primary:hover) {
  transform: translateY(-1px);
  filter: brightness(1.05);
  box-shadow:
    0 16px 32px rgba(79, 124, 255, 0.4),
    inset 0 1px 0 rgba(255, 255, 255, 0.34);
}
.login-card :deep(.login-submit-btn.ant-btn-primary:active) {
  transform: translateY(0);
}
.login-tip {
  margin-top: 16px;
  text-align: center;
  color: var(--login-muted-color);
  font-size: 12px;
}
.oauth-buttons {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-top: 16px;
}
/* 第三方/扫码等次级按钮：使用更轻的磨砂按钮样式，与主按钮形成清晰层次而不过度抢眼 */
.oauth-buttons :deep(.ant-btn) {
  height: 42px;
  border-radius: 14px;
  background: var(--login-secondary-bg);
  border-color: var(--login-secondary-border);
  color: var(--login-title-color);
  font-size: 14px;
  font-weight: 500;
  -webkit-backdrop-filter: blur(10px);
  backdrop-filter: blur(10px);
  transition: background-color 0.2s ease, border-color 0.2s ease, color 0.2s ease, transform 0.18s ease;
}
.oauth-buttons :deep(.ant-btn:hover) {
  background: var(--login-secondary-hover-bg);
  border-color: var(--login-field-border-hover);
  color: var(--login-accent-text);
  transform: translateY(-1px);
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
  height: 44px;
  flex: 0 0 120px;
  border: 1px solid var(--login-field-border);
  border-radius: 12px;
  cursor: pointer;
  object-fit: cover;
  background: var(--login-field-bg);
}
/* 手机端卡片：缩小内边距与圆角以适配窄屏，同时保持磨砂玻璃和输入框风格一致 */
@media (max-width: 480px) {
  .login-card {
    padding: 28px 22px 22px;
    border-radius: 22px;
  }
  .login-remember-row {
    gap: 6px;
  }
  /* 手机端说明文字字号略收小，避免较长的安全提示在复选框右侧只剩单字换行 */
  .login-remember-tip {
    font-size: 10px;
    line-height: 1.4;
  }
}
</style>
