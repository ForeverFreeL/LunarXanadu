<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/layouts/BasicLayout.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <a-layout class="layout">
    <a-layout-sider
      v-model:collapsed="collapsed"
      :trigger="null"
      collapsible
      :width="232"
      theme="light"
      class="sider"
      breakpoint="md"
      @breakpoint="onSiderBreakpoint"
    >
      <div class="logo" @click="router.push('/dashboard')">
        <span class="logo-mark">L</span>
        <span v-if="!collapsed" class="logo-text">LunarXanadu</span>
      </div>
      <a-menu
        theme="light"
        mode="inline"
        class="sider-menu"
        :selected-keys="[route.path]"
        :open-keys="openKeys"
        @update:open-keys="(keys) => (openKeys = keys)"
        @click="onMenuClick"
      >
        <SideMenu :menus="userStore.menus" />
      </a-menu>
    </a-layout-sider>

    <a-layout class="main-layout">
      <a-layout-header class="header">
        <div class="header-left">
          <a-button type="text" class="collapse-btn" @click="collapsed = !collapsed">
            <MenuUnfoldOutlined v-if="collapsed" />
            <MenuFoldOutlined v-else />
          </a-button>
          <a-breadcrumb>
            <a-breadcrumb-item>LunarXanadu</a-breadcrumb-item>
            <a-breadcrumb-item>{{ breadcrumbTitle }}</a-breadcrumb-item>
          </a-breadcrumb>
        </div>
        <div class="header-right">
          <a-tooltip :title="t('layout.messageCenter', '消息中心')">
            <a-badge
              :count="notificationStore.unreadCount"
              :overflow-count="99"
              size="small"
              data-testid="message-badge"
            >
              <a-button type="text" class="header-icon-btn" data-testid="message-bell" @click="openMessageDrawer">
                <BellOutlined />
              </a-button>
            </a-badge>
          </a-tooltip>

          <a-dropdown :trigger="['click']">
            <a-button type="text" class="header-icon-btn" data-testid="locale-trigger">
              <GlobalOutlined />
              <span class="locale-label">{{ localeStore.isEnglish ? 'EN' : '中' }}</span>
            </a-button>
            <template #overlay>
              <a-menu :selected-keys="[localeStore.locale]" @click="onLocaleClick">
                <a-menu-item key="zh-CN">简体中文</a-menu-item>
                <a-menu-item key="en-US">English</a-menu-item>
              </a-menu>
            </template>
          </a-dropdown>

          <a-tooltip :title="t('layout.toggleTheme')">
            <a-button type="text" class="header-icon-btn" data-testid="theme-toggle" @click="themeStore.toggleMode()">
              <BulbFilled v-if="themeStore.isDark" />
              <BulbOutlined v-else />
            </a-button>
          </a-tooltip>

          <a-popover trigger="click" placement="bottomRight">
            <template #content>
              <div class="theme-panel" data-testid="theme-panel">
                <div class="theme-row">
                  <span>{{ t('layout.darkMode') }}</span>
                  <a-switch
                    :checked="themeStore.isDark"
                    data-testid="theme-dark-switch"
                    @change="(checked) => themeStore.setMode(checked ? 'dark' : 'light')"
                  />
                </div>
                <div class="theme-row">
                  <span>{{ t('layout.compactMode') }}</span>
                  <a-switch
                    :checked="themeStore.compact"
                    data-testid="theme-compact-switch"
                    @change="(checked) => themeStore.setCompact(checked)"
                  />
                </div>
                <div class="theme-row">
                  <span>{{ t('layout.themeColor') }}</span>
                </div>
                <div class="theme-colors">
                  <button
                    v-for="preset in themePresets"
                    :key="preset.value"
                    type="button"
                    class="theme-color-btn"
                    :class="{ active: themeStore.primaryColor === preset.value }"
                    :style="{ backgroundColor: preset.value }"
                    :title="preset.name"
                    :data-testid="`theme-color-${preset.value.replace('#', '')}`"
                    @click="themeStore.setPrimaryColor(preset.value)"
                  />
                </div>
                <div class="theme-row">
                  <span>{{ t('layout.sidebarColor', '菜单栏背景色') }}</span>
                </div>
                <div class="theme-colors">
                  <button
                    v-for="preset in sidebarPresets"
                    :key="preset.value"
                    type="button"
                    class="theme-color-btn"
                    :class="{ active: themeStore.siderColor === preset.value }"
                    :style="{ backgroundColor: preset.value }"
                    :title="preset.name"
                    :data-testid="`sidebar-color-${preset.value.replace('#', '')}`"
                    @click="themeStore.setSiderColor(preset.value)"
                  />
                </div>
                <div class="sidebar-custom-row">
                  <span class="sidebar-custom-label">{{ t('layout.sidebarCustomColor', '自定义背景色') }}</span>
                  <input
                    type="color"
                    class="sidebar-color-input"
                    :value="themeStore.siderColor"
                    data-testid="sidebar-color-custom"
                    @input="(event) => themeStore.setSiderColor(event.target.value)"
                  />
                </div>
                <div class="theme-row">
                  <span>{{ t('layout.sidebarTextColor', '菜单栏字体颜色') }}</span>
                </div>
                <div class="theme-colors">
                  <button
                    v-for="preset in sidebarTextPresets"
                    :key="preset.value"
                    type="button"
                    class="theme-color-btn"
                    :class="{ active: themeStore.siderTextColor === preset.value }"
                    :style="{ backgroundColor: preset.value }"
                    :title="preset.name"
                    :data-testid="`sidebar-text-color-${preset.value.replace('#', '')}`"
                    @click="themeStore.setSiderTextColor(preset.value)"
                  />
                </div>
                <div class="sidebar-custom-row">
                  <span class="sidebar-custom-label">{{ t('layout.sidebarCustomTextColor', '自定义字体颜色') }}</span>
                  <input
                    type="color"
                    class="sidebar-color-input"
                    :value="themeStore.siderTextColor"
                    data-testid="sidebar-text-color-custom"
                    @input="(event) => themeStore.setSiderTextColor(event.target.value)"
                  />
                </div>
                <a-button size="small" block class="theme-reset" data-testid="theme-reset" @click="themeStore.reset()">
                  {{ t('layout.resetTheme') }}
                </a-button>
              </div>
            </template>
            <a-button type="text" class="header-icon-btn" data-testid="theme-settings">
              <BgColorsOutlined />
            </a-button>
          </a-popover>

          <a-select
            v-if="userStore.isSuperAdmin && tenants.length"
            :value="currentTenantId"
            :options="tenantOptions"
            size="small"
            style="width: 128px"
            data-testid="tenant-switch"
            @change="onTenantChange"
          />

          <a-tag color="blue">
            {{
              userStore.userInfo?.isSuperAdmin
                ? t('layout.superAdmin')
                : userStore.userInfo?.roles?.[0]?.name || t('layout.normalUser')
            }}
          </a-tag>
          <a-dropdown>
            <span class="user-trigger">
              <UserOutlined />
              <span>{{ userStore.userInfo?.name || userStore.userInfo?.account || t('layout.user') }}</span>
            </span>
            <template #overlay>
              <a-menu @click="onUserMenuClick">
                <a-menu-item key="changePassword">
                  <KeyOutlined />
                  {{ t('layout.changePassword') }}
                </a-menu-item>
                <a-menu-item key="about">
                  <InfoCircleOutlined />
                  {{ t('layout.about') }}
                </a-menu-item>
                <a-menu-item key="logout">
                  <LogoutOutlined />
                  {{ t('layout.logout') }}
                </a-menu-item>
              </a-menu>
            </template>
          </a-dropdown>
        </div>
      </a-layout-header>

      <a-layout-content class="content">
        <router-view />
      </a-layout-content>
    </a-layout>
  </a-layout>

  <div v-if="watermarkEnabled" class="watermark-layer" data-testid="watermark-layer" aria-hidden="true">
    <span v-for="n in 24" :key="n" class="watermark-item">{{ watermarkText }}</span>
  </div>

  <a-modal
    v-model:open="passwordModal.open"
    :title="t('layout.changePassword')"
    :confirm-loading="passwordModal.saving"
    :width="460"
    destroy-on-close
    @ok="handleChangePasswordOk"
  >
    <a-form ref="passwordFormRef" :model="passwordForm" :rules="passwordRules" layout="vertical">
      <a-form-item :label="t('layout.oldPassword')" name="oldPassword">
        <a-input-password v-model:value="passwordForm.oldPassword" :placeholder="t('layout.oldPasswordPlaceholder')" />
      </a-form-item>
      <a-form-item :label="t('layout.newPassword')" name="newPassword">
        <a-input-password
          v-model:value="passwordForm.newPassword"
          :placeholder="t('layout.newPasswordPlaceholder')"
        />
      </a-form-item>
      <a-form-item :label="t('layout.confirmPassword')" name="confirmPassword">
        <a-input-password
          v-model:value="passwordForm.confirmPassword"
          :placeholder="t('layout.confirmPasswordPlaceholder')"
        />
      </a-form-item>
    </a-form>
    <div class="password-tip">{{ t('layout.passwordTip') }}</div>
  </a-modal>

  <a-drawer
    v-model:open="messageDrawer.open"
    :title="t('layout.messageCenter', '消息中心')"
    :width="430"
    destroy-on-close
  >
    <div data-testid="message-drawer">
      <div class="message-drawer-toolbar">
        <span>{{ t('layout.unreadMessages', '未读消息') }}：{{ notificationStore.unreadCount }}</span>
        <a-button
          size="small"
          :disabled="notificationStore.unreadCount === 0"
          data-testid="drawer-read-all"
          @click="handleReadAll"
        >
          {{ t('layout.markAllRead', '全部已读') }}
        </a-button>
      </div>
      <a-spin :spinning="messageDrawer.loading">
        <a-empty v-if="!messageDrawer.items.length" :description="t('layout.noMessages', '暂无消息')" />
        <a-list v-else :data-source="messageDrawer.items" size="small" item-layout="vertical">
          <template #renderItem="{ item }">
            <a-list-item>
              <template #actions>
                <a v-if="!item.isRead" @click="handleReadMessage(item)">{{ t('layout.markRead', '标记已读') }}</a>
              </template>
              <a-list-item-meta>
                <template #title>
                  <a-badge :dot="!item.isRead">
                    <span class="message-drawer-title">{{ item.title }}</span>
                  </a-badge>
                </template>
                <template #description>
                  <div class="message-drawer-meta">
                    {{ item.senderName || 'system' }} · {{ formatTime(item.createTime) }}
                  </div>
                  <div class="message-drawer-content">{{ item.content }}</div>
                </template>
              </a-list-item-meta>
            </a-list-item>
          </template>
        </a-list>
      </a-spin>
    </div>
    <template #footer>
      <a-button v-if="hasMessageMenu" block data-testid="drawer-view-all" @click="goMessageCenter">
        {{ t('layout.viewAllMessages', '查看全部消息') }}
      </a-button>
    </template>
  </a-drawer>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, nextTick, onMounted, onUnmounted, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message, Modal } from 'ant-design-vue';
import {
  BellOutlined,
  BgColorsOutlined,
  BulbFilled,
  BulbOutlined,
  GlobalOutlined,
  InfoCircleOutlined,
  KeyOutlined,
  LogoutOutlined,
  MenuFoldOutlined,
  MenuUnfoldOutlined,
  UserOutlined,
} from '@ant-design/icons-vue';
import SideMenu from './SideMenu.vue';
import { useUserStore } from '../stores/user';
import { useNotificationStore } from '../stores/notification';
import { useThemeStore, themePresets, sidebarPresets, sidebarTextPresets } from '../stores/theme';
import { useLocaleStore } from '../stores/locale';
import { changePassword } from '../api/auth';
import { TENANT_ID_KEY } from '../api/http';
import { getTenants } from '../api/operations';
import { getMyMessages, markAllMessagesRead, markMessageRead } from '../api/realtime';
import { formatTime } from '../utils/format';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const notificationStore = useNotificationStore();
const themeStore = useThemeStore();
const localeStore = useLocaleStore();
// 方法说明：t —— t 的业务/交互处理
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 响应式状态/监听：collapsed
const collapsed = ref(false);

// 方法说明：hasMenuPath —— has 菜单路径
function hasMenuPath(menus, path) {
  for (const menu of menus || []) {
    if (menu.path === path) {
      return true;
    }
    if (menu.children?.length && hasMenuPath(menu.children, path)) {
      return true;
    }
  }
  return false;
}

// 响应式状态/监听：hasMessageMenu（has 消息菜单）
const hasMessageMenu = computed(() => hasMenuPath(userStore.menus, '/message'));

// 响应式状态/监听：messageDrawer（消息 Drawer）
const messageDrawer = reactive({ open: false, loading: false, items: [] });

// 方法说明：loadDrawerMessages —— 加载 Drawer 消息
async function loadDrawerMessages() {
  messageDrawer.loading = true;
  try {
    const data = await getMyMessages({ pageIndex: 1, pageSize: 10 });
    messageDrawer.items = data.items || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    messageDrawer.loading = false;
  }
}

// 方法说明：openMessageDrawer —— 打开消息 Drawer
async function openMessageDrawer() {
  messageDrawer.open = true;
  await loadDrawerMessages();
  notificationStore.loadUnreadCount();
}

// 方法说明：handleReadMessage —— 处理读取消息
async function handleReadMessage(item) {
  if (item.isRead) {
    return;
  }
  try {
    await markMessageRead(item.id);
    item.isRead = true;
    await notificationStore.loadUnreadCount();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：handleReadAll —— 处理读取全部
async function handleReadAll() {
  try {
    await markAllMessagesRead();
    messageDrawer.items.forEach((item) => {
      item.isRead = true;
    });
    notificationStore.unreadCount = 0;
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：goMessageCenter —— go 消息居中
function goMessageCenter() {
  messageDrawer.open = false;
  router.push('/message');
}

// 响应式状态/监听：tenants（租户）
const tenants = ref([]);
// 响应式状态/监听：currentTenantId（当前页租户编号）
const currentTenantId = ref(Number(localStorage.getItem(TENANT_ID_KEY)) || 1);
// 响应式状态/监听：tenantOptions（租户选项列表）
const tenantOptions = computed(() =>
  tenants.value.map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })),
);

// 方法说明：loadTenants —— 加载租户
async function loadTenants() {
  if (!userStore.isSuperAdmin) {
    return;
  }
  try {
    const data = await getTenants({ pageIndex: 1, pageSize: 200 });
    tenants.value = data.items || [];
  } catch {
    tenants.value = [];
  }
}

// 方法说明：onTenantChange —— 事件租户修改
function onTenantChange(value) {
  currentTenantId.value = value;
  localStorage.setItem(TENANT_ID_KEY, String(value));
  window.location.reload();
}

onMounted(() => {
  notificationStore.connect();
  loadTenants();
  if (localStorage.getItem('lunarxanadu_force_password_change') === '1') {
    localStorage.removeItem('lunarxanadu_force_password_change');
    openChangePassword();
  }
});

onUnmounted(() => {
  notificationStore.disconnect();
});

// 响应式状态/监听：breadcrumbTitle（breadcrumb 标题）
const breadcrumbTitle = computed(() => {
  const fallback = route.meta.title || t('layout.workbench');
  return localeStore.t(`menu.${route.path}`, fallback);
});

// 响应式状态/监听：watermarkEnabled（watermark 已启用）
const watermarkEnabled = computed(() => !!userStore.userInfo?.watermarkEnabled);
// 响应式状态/监听：watermarkText
const watermarkText = computed(() => {
  const user = userStore.userInfo?.name || userStore.userInfo?.account || '';
  const extra = userStore.userInfo?.watermarkText || 'LunarXanadu';
  return user ? `${user} · ${extra}` : extra;
});

// 方法说明：collectDirKeys —— collect Dir 密钥
function collectDirKeys(menus, result = []) {
  for (const menu of menus || []) {
    if (menu.children?.length) {
      result.push(`dir-${menu.id}`);
      collectDirKeys(menu.children, result);
    }
  }
  return result;
}

// 响应式状态/监听：openKeys（打开密钥）
const openKeys = ref(collectDirKeys(userStore.menus));

// 方法说明：onMenuClick —— 事件菜单 Click
function onMenuClick({ key }) {
  if (typeof key === 'string' && key.startsWith('/')) {
    router.push(key);
  }
}

// 方法说明：onSiderBreakpoint —— 事件 Sider Breakpoint
function onSiderBreakpoint(broken) {
  if (broken) {
    collapsed.value = true;
  }
}

// 方法说明：onLocaleClick —— 事件 Locale Click
function onLocaleClick({ key }) {
  localeStore.setLocale(key);
}

// 方法说明：onUserMenuClick —— 事件用户菜单 Click
function onUserMenuClick({ key }) {
  if (key === 'changePassword') {
    openChangePassword();
    return;
  }
  if (key === 'about') {
    router.push('/about');
    return;
  }
  if (key === 'logout') {
    Modal.confirm({
      title: t('layout.logoutConfirmTitle'),
      content: t('layout.logoutConfirmContent'),
      okText: t('layout.logoutOk'),
      cancelText: localeStore.isEnglish ? 'Cancel' : '取消',
      onOk: async () => {
        notificationStore.disconnect();
        await userStore.logout();
        notificationStore.reset();
        window.location.href = '/login';
      },
    });
  }
}

// 响应式状态/监听：passwordModal（密码弹窗状态）
const passwordModal = reactive({ open: false, saving: false });
// 响应式状态/监听：passwordFormRef（密码表单数据 Ref）
const passwordFormRef = ref();
// 响应式状态/监听：passwordForm（密码表单数据）
const passwordForm = reactive({
  oldPassword: '',
  newPassword: '',
  confirmPassword: '',
});

// 响应式状态/监听：passwordRules（密码校验规则）
const passwordRules = computed(() => ({
  oldPassword: [{ required: true, message: t('layout.oldPasswordRequired'), trigger: 'blur' }],
  newPassword: [
    { required: true, message: t('layout.newPasswordRequired'), trigger: 'blur' },
    { min: 8, max: 64, message: t('layout.newPasswordLength'), trigger: 'blur' },
  ],
  confirmPassword: [
    { required: true, message: t('layout.confirmPasswordRequired'), trigger: 'blur' },
    {
      validator: (_, value) => {
        if (!value) {
          return Promise.resolve();
        }
        return value === passwordForm.newPassword
          ? Promise.resolve()
          : Promise.reject(new Error(t('layout.passwordMismatch')));
      },
      trigger: 'blur',
    },
  ],
}));

// 方法说明：openChangePassword —— 打开修改密码
function openChangePassword() {
  passwordForm.oldPassword = '';
  passwordForm.newPassword = '';
  passwordForm.confirmPassword = '';
  passwordModal.open = true;
  nextTick(() => passwordFormRef.value?.clearValidate());
}

// 方法说明：handleChangePasswordOk —— 处理修改密码 Ok
async function handleChangePasswordOk() {
  try {
    await passwordFormRef.value.validate();
  } catch {
    return;
  }

  passwordModal.saving = true;
  try {
    await changePassword({
      oldPassword: passwordForm.oldPassword,
      newPassword: passwordForm.newPassword,
    });
    message.success(t('layout.passwordChanged'));
    passwordModal.open = false;
    notificationStore.disconnect();
    await userStore.logout();
    notificationStore.reset();
    window.location.href = '/login';
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    passwordModal.saving = false;
  }
}
</script>

<style scoped>
.watermark-layer {
  position: fixed;
  inset: -20%;
  z-index: 9999;
  pointer-events: none;
  user-select: none;
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  align-content: space-around;
  transform: rotate(-22deg);
  opacity: 0.08;
}
.watermark-item {
  font-size: 20px;
  font-weight: 600;
  white-space: nowrap;
  color: var(--lx-text);
}
.layout {
  height: 100vh;
  overflow: hidden;
  background: var(--lx-bg-layout);
}
.main-layout {
  height: 100vh;
  min-width: 0;
  overflow: hidden;
}
.sider {
  height: 100vh;
  position: sticky;
  top: 0;
  overflow: hidden;
  background: var(--lx-sider-bg, #001529) !important;
}
.sider :deep(.ant-layout-sider-children) {
  display: flex;
  flex-direction: column;
  height: 100%;
  background: var(--lx-sider-bg, #001529) !important;
}
.sider-menu {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  overflow-x: hidden;
  background: transparent !important;
  border-inline-end: none !important;
}
.sider-menu::-webkit-scrollbar {
  width: 6px;
}
.sider-menu::-webkit-scrollbar-thumb {
  background: rgba(128, 128, 128, 0.35);
  border-radius: 3px;
}
.sider-menu :deep(.ant-menu-sub.ant-menu-inline) {
  background: rgba(0, 0, 0, 0.12) !important;
}
.sider-menu :deep(.ant-menu-item),
.sider-menu :deep(.ant-menu-submenu-title) {
  background-color: transparent !important;
  color: var(--lx-sider-text, #d9d9d9) !important;
}
.sider-menu :deep(.ant-menu-item a),
.sider-menu :deep(.ant-menu-submenu-arrow) {
  color: var(--lx-sider-text, #d9d9d9) !important;
}
.sider-menu :deep(.ant-menu-item:hover),
.sider-menu :deep(.ant-menu-item-active),
.sider-menu :deep(.ant-menu-submenu-title:hover),
.sider-menu :deep(.ant-menu-submenu-active > .ant-menu-submenu-title),
.sider-menu :deep(.ant-menu-submenu-open > .ant-menu-submenu-title) {
  background-color: color-mix(in srgb, var(--lx-primary) 18%, transparent) !important;
}
.sider-menu :deep(.ant-menu-item-selected) {
  background-color: var(--lx-primary) !important;
}
.sider-menu :deep(.ant-menu-item-selected),
.sider-menu :deep(.ant-menu-item-selected a) {
  color: var(--lx-sider-text, #ffffff) !important;
}
.logo {
  height: 56px;
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 0 18px;
  cursor: pointer;
  color: #fff;
  overflow: hidden;
  white-space: nowrap;
}
.logo-mark {
  width: 30px;
  height: 30px;
  border-radius: 8px;
  background: var(--lx-primary);
  color: #fff;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-weight: 700;
}
.logo-text {
  font-size: 18px;
  font-weight: 600;
  letter-spacing: 0.5px;
  color: var(--lx-sider-text, #d9d9d9);
}
.header {
  height: 56px;
  line-height: 56px;
  padding: 0 20px 0 8px;
  background: var(--lx-header-bg);
  color: var(--lx-text);
  display: flex;
  align-items: center;
  justify-content: space-between;
  box-shadow: 0 1px 4px rgba(0, 21, 41, 0.08);
}
.header-left {
  display: flex;
  align-items: center;
  gap: 8px;
}
.header-right {
  display: flex;
  align-items: center;
  gap: 10px;
}
.header-icon-btn {
  color: var(--lx-text);
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.locale-label {
  font-size: 13px;
  font-weight: 600;
}
.collapse-btn {
  font-size: 18px;
  color: var(--lx-text);
}
.user-trigger {
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: var(--lx-text);
}
.content {
  flex: 1;
  min-height: 0;
  margin: 16px;
  padding: 16px;
  background: var(--lx-bg-container);
  border-radius: 8px;
  overflow: auto;
  color: var(--lx-text);
}
.password-tip {
  color: var(--lx-text-secondary);
  font-size: 12px;
}
.message-drawer-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
  color: var(--lx-text-secondary);
}
.message-drawer-meta {
  font-size: 12px;
  color: var(--lx-text-secondary);
  margin-bottom: 4px;
}
.message-drawer-content {
  white-space: pre-wrap;
  word-break: break-word;
  color: var(--lx-text);
}
.theme-panel {
  width: 252px;
  max-height: 520px;
  overflow-y: auto;
  padding-right: 2px;
}
.theme-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 10px;
}
.theme-colors {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-bottom: 12px;
}
.sidebar-custom-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
}
.sidebar-custom-label {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.sidebar-color-input {
  width: 34px;
  height: 26px;
  padding: 0;
  border: 1px solid var(--lx-border);
  border-radius: 4px;
  background: transparent;
  cursor: pointer;
}
.theme-color-btn {
  width: 26px;
  height: 26px;
  border-radius: 50%;
  border: 2px solid transparent;
  cursor: pointer;
  outline: none;
  padding: 0;
}
.theme-color-btn.active {
  border-color: var(--lx-text);
  box-shadow: 0 0 0 2px var(--lx-bg-container) inset;
}
@media (max-width: 768px) {
  .header {
    padding: 0 8px;
  }
  .header-right {
    gap: 4px;
  }
  .header :deep(.ant-tag) {
    display: none;
  }
  .logo {
    padding: 0 12px;
  }
}
</style>
