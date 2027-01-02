<!--
  文件说明：src/LunarXanadu.Frontend/src/layouts/BasicLayout.vue
  模块职责：后台管理系统的基础布局壳，承载侧边栏菜单、顶部工具栏、页面内容区以及全局交互弹层。
  主要功能：
  - 左侧可折叠侧边栏：Logo 返回工作台、SideMenu 渲染后端菜单、点击菜单路由跳转、响应式断点自动收起；
  - 顶部栏：历史打开页面标签栏、顶部菜单搜索、消息中心铃铛（未读数角标 + 消息抽屉）、中英文切换、
    主题设置面板（暗色模式/主色/侧边栏背景色与文字色/紧凑模式/恢复默认）、超级管理员租户切换、用户菜单（改密/关于/退出）；
  - 内容区 router-view 渲染业务页面；支持按用户配置叠加防截屏水印层；
  - 修改密码弹窗：校验原密码/新密码/确认密码，成功后强制退出重新登录；
  - 消息抽屉：拉取最近 10 条站内消息，支持单条已读、全部已读、跳转消息中心；
  - 生命周期：挂载时建立 SignalR 实时通知连接、加载租户列表、处理强制改密标记；卸载时断开实时连接。
-->
<template>
  <a-layout class="layout">
    <!-- 侧边栏：仅桌面/平板宽度显示；受控折叠（trigger 置空由顶栏按钮控制），屏幕宽度小于 md 断点时自动收起；手机端改用抽屉菜单 -->
    <a-layout-sider
      v-if="!isMobile"
      v-model:collapsed="collapsed"
      :trigger="null"
      collapsible
      :width="232"
      :theme="themeStore.isDark ? 'dark' : 'light'"
      class="sider"
      breakpoint="md"
      @breakpoint="onSiderBreakpoint"
    >
      <div class="logo" data-testid="layout-brand" @click="router.push('/dashboard')">
        <!-- 租户品牌 Logo：配置 Logo 图片时展示图片，否则展示品牌文字标记；右侧显示品牌名称 -->
        <img v-if="brandingStore.logoUrl" :src="brandingStore.logoUrl" class="logo-image" alt="logo" />
        <span v-else class="logo-mark">{{ brandingStore.displayMark }}</span>
        <span v-if="!collapsed" class="logo-text">{{ brandingStore.brandName || 'LunarXanadu' }}</span>
      </div>
      <a-menu
        :theme="themeStore.isDark ? 'dark' : 'light'"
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
          <!-- 导航按钮：桌面端展开/收起侧边栏，手机端打开左侧抽屉菜单 -->
          <a-button
            type="text"
            class="collapse-btn"
            aria-label="打开导航菜单"
            data-testid="layout-nav-trigger"
            @click="handleNavToggle"
          >
            <MenuOutlined v-if="isMobile" />
            <MenuUnfoldOutlined v-else-if="collapsed" />
            <MenuFoldOutlined v-else />
          </a-button>
        </div>
        <div class="header-right">
          <!-- 菜单搜索：输入关键字匹配当前用户可访问的页面菜单，下拉结果点击后在当前页面跳转 -->
          <div ref="menuSearchBoxRef" class="header-menu-search" data-testid="menu-search-box">
            <a-input
              v-model:value="menuSearchKeyword"
              allow-clear
              size="small"
              placeholder="搜索菜单"
              data-testid="menu-search-input"
              @focus="menuSearchOpen = true"
              @input="menuSearchOpen = true"
            >
              <template #prefix><SearchOutlined /></template>
            </a-input>
            <div
              v-if="menuSearchOpen && menuSearchKeyword.trim()"
              class="menu-search-dropdown"
              data-testid="menu-search-dropdown"
            >
              <div v-if="!menuSearchResults.length" class="menu-search-empty">未找到匹配菜单</div>
              <button
                v-for="item in menuSearchResults"
                :key="item.path"
                type="button"
                class="menu-search-item"
                :data-testid="`menu-search-item-${item.path}`"
                @mousedown.prevent="goMenuSearchResult(item)"
              >
                <component :is="resolveIcon(item.icon)" class="menu-search-item-icon" />
                <span class="menu-search-item-name">{{ getMenuSearchTitle(item) }}</span>
                <span class="menu-search-item-path">{{ item.path }}</span>
              </button>
            </div>
          </div>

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

          <!-- 租户切换器：仅超级管理员且存在可切换租户时显示，切换后写入本地租户 ID 并整页刷新以切换租户上下文 -->
          <a-select
            v-if="userStore.isSuperAdmin && tenants.length"
            :value="currentTenantId"
            :options="tenantOptions"
            size="small"
            class="header-tenant-switch"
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
              <span class="user-name">{{ userStore.userInfo?.name || userStore.userInfo?.account || t('layout.user') }}</span>
            </span>
            <template #overlay>
              <a-menu @click="onUserMenuClick">
                <a-menu-item key="changePassword">
                  <KeyOutlined />
                  {{ t('layout.changePassword') }}
                </a-menu-item>
                <a-menu-item key="twoFactor" data-testid="two-factor-entry">
                  <SafetyOutlined />
                  {{ t('layout.twoFactor', '两步验证') }}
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

      <!-- 历史打开记录标签栏：位于页头下方独立成栏，支持左右按钮、滚轮与滚动条手动滚动，并记录访问历史 -->
      <div class="route-tabs-wrapper">
        <button
          type="button"
          class="route-tabs-nav"
          :disabled="!canScrollTabsLeft"
          title="向左滚动标签"
          data-testid="route-tabs-scroll-left"
          @click="scrollRouteTabs(-1)"
        >
          <LeftOutlined />
        </button>
        <div
          ref="routeTabsBarRef"
          class="route-tabs-bar"
          data-testid="route-history-tabs"
          @scroll="updateRouteTabScrollState"
          @wheel="onRouteTabsWheel"
        >
          <div
            v-for="tab in historyTabs"
            :key="tab.path"
            class="history-tab"
            :class="{ 'is-active': route.path === tab.path }"
            :data-testid="`route-history-tab-${tab.path}`"
            :title="getHistoryTabTitle(tab)"
            @click="goHistoryTab(tab)"
          >
            <span class="history-tab-title">{{ getHistoryTabTitle(tab) }}</span>
            <CloseOutlined
              v-if="tab.path !== '/dashboard'"
              class="history-tab-close"
              @click.stop="closeHistoryTab(tab)"
            />
          </div>
        </div>
        <button
          type="button"
          class="route-tabs-nav"
          :disabled="!canScrollTabsRight"
          title="向右滚动标签"
          data-testid="route-tabs-scroll-right"
          @click="scrollRouteTabs(1)"
        >
          <RightOutlined />
        </button>
      </div>

      <a-layout-content class="content">
        <!-- 当前页面菜单下配置了关联在线表单的按钮时，在内容区顶部渲染动态按钮栏；点击以弹窗打开对应表单 -->
        <div v-if="formLinkedButtons.length" class="page-form-button-bar" data-testid="page-form-button-bar">
          <a-space wrap>
            <a-button
              v-for="btn in formLinkedButtons"
              :key="btn.id"
              type="primary"
              ghost
              :data-testid="`page-form-button-${btn.id}`"
              @click="openLinkedForm(btn)"
            >
              {{ btn.name }}
            </a-button>
          </a-space>
        </div>
        <router-view />
      </a-layout-content>
    </a-layout>
  </a-layout>

  <!-- 手机端抽屉菜单：复用同一菜单树与菜单搜索数据，顶部显示品牌与关闭按钮，底部保留超管租户切换，避免窄屏侧栏挤压内容 -->
  <a-drawer
    v-if="isMobile"
    v-model:open="mobileMenuOpen"
    placement="left"
    :width="280"
    :closable="false"
    :body-style="{ padding: '0' }"
    root-class-name="mobile-nav-drawer"
  >
    <div class="mobile-nav-inner" data-testid="mobile-nav-content">
      <div class="mobile-nav-header">
        <div class="logo mobile-nav-logo" data-testid="layout-brand" @click="goHomeFromMobileNav">
          <img v-if="brandingStore.logoUrl" :src="brandingStore.logoUrl" class="logo-image" alt="logo" />
          <span v-else class="logo-mark">{{ brandingStore.displayMark }}</span>
          <span class="logo-text">{{ brandingStore.brandName || 'LunarXanadu' }}</span>
        </div>
        <a-button type="text" class="mobile-nav-close" aria-label="关闭菜单" @click="mobileMenuOpen = false">
          <CloseOutlined />
        </a-button>
      </div>
      <div class="mobile-nav-search">
        <a-input
          v-model:value="menuSearchKeyword"
          allow-clear
          size="small"
          placeholder="搜索菜单"
          data-testid="mobile-menu-search-input"
          @focus="menuSearchOpen = true"
          @input="menuSearchOpen = true"
        >
          <template #prefix><SearchOutlined /></template>
        </a-input>
        <div v-if="menuSearchKeyword.trim()" class="mobile-menu-search-results" data-testid="mobile-menu-search-results">
          <div v-if="!menuSearchResults.length" class="menu-search-empty">未找到匹配菜单</div>
          <button
            v-for="item in menuSearchResults"
            :key="item.path"
            type="button"
            class="menu-search-item"
            :data-testid="`mobile-menu-search-item-${item.path}`"
            @click="goMobileSearchResult(item)"
          >
            <component :is="resolveIcon(item.icon)" class="menu-search-item-icon" />
            <span class="menu-search-item-name">{{ getMenuSearchTitle(item) }}</span>
          </button>
        </div>
      </div>
      <a-menu
        :theme="themeStore.isDark ? 'dark' : 'light'"
        mode="inline"
        class="sider-menu mobile-sider-menu"
        :selected-keys="[route.path]"
        :open-keys="openKeys"
        @update:open-keys="(keys) => (openKeys = keys)"
        @click="onMenuClick"
      >
        <SideMenu :menus="userStore.menus" />
      </a-menu>
      <div v-if="userStore.isSuperAdmin && tenants.length" class="mobile-nav-footer">
        <div class="mobile-nav-footer-label">切换租户</div>
        <a-select
          :value="currentTenantId"
          :options="tenantOptions"
          size="small"
          style="width: 100%"
          data-testid="mobile-tenant-switch"
          @change="onTenantChange"
        />
      </div>
    </div>
  </a-drawer>

  <!-- 按钮关联在线表单弹窗：点击页面动态按钮后在弹窗中渲染对应在线表单填写界面 -->
  <a-modal
    v-model:open="linkedFormModal.open"
    :title="linkedFormModal.title"
    width="900px"
    :footer="null"
    destroy-on-close
    wrap-class-name="lx-form-modal"
  >
    <online-form-widget
      v-if="linkedFormModal.formId"
      :form-id="linkedFormModal.formId"
      :show-title="false"
      @submitted="handleLinkedFormSubmitted"
    />
  </a-modal>

  <!-- 安全水印层：仅当当前用户启用 watermarkEnabled 时渲染，重复 24 次用户名水印并禁用鼠标事件穿透操作 -->
  <div v-if="watermarkEnabled" class="watermark-layer" data-testid="watermark-layer" aria-hidden="true">
    <span v-for="n in 24" :key="n" class="watermark-item">{{ watermarkText }}</span>
  </div>

  <!-- 修改密码弹窗：destroy-on-close 保证每次打开重建表单，确认时触发 handleChangePasswordOk 校验并提交 -->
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
    <!-- 密码策略提示：修改密码弹窗打开时异步读取当前安全策略并展示复杂度与历史防复用规则 -->
    <div v-if="passwordPolicyText" class="password-tip password-policy-tip" data-testid="password-policy-tip">{{ passwordPolicyText }}</div>
    <div class="password-tip">{{ t('layout.passwordTip') }}</div>
  </a-modal>

  <!-- 两步验证弹窗：展示启用状态、认证器密钥/绑定地址与动态码输入，支持启用或关闭 TOTP -->
  <a-modal
    v-model:open="totpModal.open"
    :title="t('layout.twoFactor', '两步验证')"
    :confirm-loading="totpModal.saving"
    :width="560"
    destroy-on-close
    data-testid="totp-modal"
    @ok="handleTotpOk"
  >
    <a-alert
      :type="totpModal.enabled ? 'success' : 'info'"
      show-icon
      :message="totpModal.enabled ? t('layout.twoFactorEnabled', '已启用两步验证') : t('layout.twoFactorDisabled', '未启用两步验证')"
      style="margin-bottom: 12px"
    />
    <div class="password-tip" style="margin-bottom: 12px">{{ t('layout.twoFactorTip') }}</div>
    <div v-if="!totpModal.enabled" style="margin-bottom: 12px">
      <a-button data-testid="totp-setup-btn" :loading="totpModal.setupLoading" @click="handleTotpSetup">
        {{ t('layout.twoFactorSetup', '生成绑定密钥') }}
      </a-button>
    </div>
    <template v-if="totpModal.secret">
      <a-descriptions bordered :column="1" size="small" style="margin-bottom: 12px">
        <a-descriptions-item :label="t('layout.twoFactorSecretLabel', '手动录入密钥')">
          <code data-testid="totp-secret">{{ totpModal.secret }}</code>
        </a-descriptions-item>
        <a-descriptions-item :label="t('layout.twoFactorUriLabel', '认证器绑定地址')">
          <code data-testid="totp-uri" style="word-break: break-all">{{ totpModal.otpauthUri }}</code>
        </a-descriptions-item>
      </a-descriptions>
    </template>
    <a-form layout="vertical">
      <a-form-item :label="t('layout.twoFactorCode', '6 位动态验证码')" required>
        <a-input
          v-model:value="totpModal.code"
          :maxlength="8"
          placeholder="000000"
          autocomplete="one-time-code"
          data-testid="totp-code"
        />
      </a-form-item>
    </a-form>
  </a-modal>

  <!-- 消息中心抽屉：展示最近 10 条站内消息，支持单条标记已读、全部已读，按菜单权限决定是否显示“查看全部消息”入口 -->
  <a-drawer
    v-model:open="messageDrawer.open"
    :title="t('layout.messageCenter', '消息中心')"
    :width="isMobile ? '92%' : 430"
    root-class-name="message-drawer-root"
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
// 脚本逻辑区：布局壳的响应式状态、权限/租户加载、消息抽屉、主题与语言切换、用户菜单与改密流程。
import { computed, nextTick, onMounted, onUnmounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message, Modal } from 'ant-design-vue';
import {
  BellOutlined,
  BgColorsOutlined,
  CloseOutlined,
  GlobalOutlined,
  InfoCircleOutlined,
  KeyOutlined,
  LeftOutlined,
  LogoutOutlined,
  MenuFoldOutlined,
  MenuOutlined,
  MenuUnfoldOutlined,
  RightOutlined,
  SafetyOutlined,
  SearchOutlined,
  UserOutlined,
} from '@ant-design/icons-vue';
import SideMenu from './SideMenu.vue';
import { useUserStore } from '../stores/user';
import { useNotificationStore } from '../stores/notification';
import { useThemeStore, themePresets, sidebarPresets, sidebarTextPresets } from '../stores/theme';
import { useLocaleStore } from '../stores/locale';
import { useBrandingStore } from '../stores/branding';
import { changePassword, disableTotp, enableTotp, getPasswordPolicy, getTotpStatus, heartbeat, setupTotp } from '../api/auth';
import { TENANT_ID_KEY } from '../api/http';
import { getTenants } from '../api/operations';
import { getRuntimeFormButtons } from '../api/system';
import OnlineFormWidget from '../components/OnlineFormWidget.vue';
import { useIsMobile } from '../composables/useResponsive';
import { getMyMessages, markAllMessagesRead, markMessageRead } from '../api/realtime';
import { formatTime } from '../utils/format';
import { resolveIcon } from '../utils/icons';
import { clearRememberedCredentials } from '../utils/rememberPassword';

// 当前路由对象：用于读取路由 meta 标题与同步菜单选中状态。
const route = useRoute();
// 路由实例：用于菜单跳转、关于页跳转与退出后重定向。
const router = useRouter();
// 用户仓库：提供登录令牌、用户资料、角色/权限与菜单树。
const userStore = useUserStore();
// 通知仓库：管理未读消息数、SignalR 实时连接与强制下线处理。
const notificationStore = useNotificationStore();
// 主题仓库：管理亮暗模式、主色、紧凑模式与侧边栏配色。
const themeStore = useThemeStore();
// 语言仓库：提供当前语言、Ant Design 语言包与翻译方法。
const localeStore = useLocaleStore();
// 品牌仓库：保存当前租户 Logo、品牌名称与副标题，用于左上角品牌区渲染与保存后即时更新。
const brandingStore = useBrandingStore();
// 布局内翻译快捷方法：等价于 localeStore.t(key, fallback, params)。
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 侧边栏是否收起：false 展开显示完整菜单，true 仅显示图标；由顶栏按钮或响应式断点控制。
const collapsed = ref(false);
// 是否手机视口（≤768px）：手机端不渲染固定侧边栏，改用顶栏按钮打开左侧抽屉菜单。
const isMobile = useIsMobile();
// 手机端抽屉菜单是否展开：点击顶栏菜单按钮打开，点击菜单项/遮罩/关闭按钮或路由切换后自动关闭。
const mobileMenuOpen = ref(false);

/**
 * 顶栏导航按钮点击：手机端打开抽屉菜单（不改变桌面端折叠状态），桌面端切换侧边栏展开/收起。
 */
function handleNavToggle() {
  if (isMobile.value) {
    mobileMenuOpen.value = true;
    return;
  }
  collapsed.value = !collapsed.value;
}

/**
 * 手机抽屉菜单品牌区点击：关闭抽屉并返回工作台首页。
 */
function goHomeFromMobileNav() {
  mobileMenuOpen.value = false;
  router.push('/dashboard');
}

/**
 * 手机抽屉菜单搜索结果点击：清空关键字与下拉状态，关闭抽屉并跳转到目标页面。
 * @param {{path: string}} item 搜索结果菜单项
 */
function goMobileSearchResult(item) {
  menuSearchKeyword.value = '';
  menuSearchOpen.value = false;
  mobileMenuOpen.value = false;
  router.push(item.path);
}

/**
 * 递归判断菜单树中是否存在指定路径的菜单节点（用于决定是否展示消息中心入口）。
 * @param {Array} menus 菜单树
 * @param {string} path 目标路由路径
 * @returns {boolean} 是否存在
 */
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

// 当前用户菜单中是否包含 /message（消息中心）：无权限时不显示抽屉底部的“查看全部消息”按钮。
const hasMessageMenu = computed(() => hasMenuPath(userStore.menus, '/message'));

// 消息抽屉状态：open 控制抽屉显隐，loading 控制列表加载中遮罩，items 保存最近 10 条站内消息。
const messageDrawer = reactive({ open: false, loading: false, items: [] });

// 当前页面菜单下配置了关联在线表单的按钮列表；点击按钮后在弹窗中打开对应在线表单
const formLinkedButtons = ref([]);
// 关联在线表单按钮弹窗状态：title 为按钮名称，formId 为按钮关联的在线表单主键
const linkedFormModal = reactive({ open: false, title: '', formId: null });
// 按钮查询请求序号，避免快速切换页面时旧请求结果覆盖当前页面按钮
let runtimeButtonsRequestId = 0;
// 按当前路由菜单加载关联在线表单按钮；无菜单或加载失败时保持空列表不阻断页面
async function loadFormLinkedButtons() {
  const menuId = route.meta?.menuId;
  const requestId = ++runtimeButtonsRequestId;
  if (!menuId) {
    formLinkedButtons.value = [];
    return;
  }
  try {
    const list = await getRuntimeFormButtons(menuId);
    if (requestId === runtimeButtonsRequestId) formLinkedButtons.value = Array.isArray(list) ? list : [];
  } catch {
    if (requestId === runtimeButtonsRequestId) formLinkedButtons.value = [];
  }
}
// 点击动态按钮打开对应在线表单弹窗
function openLinkedForm(btn) {
  if (!btn?.formDefId) return;
  linkedFormModal.title = btn.name || '在线表单';
  linkedFormModal.formId = btn.formDefId;
  linkedFormModal.open = true;
}
// 弹窗内表单提交成功后关闭弹窗
function handleLinkedFormSubmitted() {
  linkedFormModal.open = false;
}
// 当前路由菜单变化时重新加载页面关联表单按钮
watch(() => route.meta?.menuId, () => loadFormLinkedButtons(), { immediate: true });

/**
 * 加载消息抽屉列表：请求当前用户最新 10 条站内消息并写入 messageDrawer.items。
 * 请求异常由 http 响应拦截器统一提示；finally 确保加载状态复位。
 */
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

/**
 * 点击页头消息铃铛：打开消息抽屉、加载最新消息列表，并同时刷新未读数量角标。
 */
async function openMessageDrawer() {
  messageDrawer.open = true;
  await loadDrawerMessages();
  notificationStore.loadUnreadCount();
}

/**
 * 将单条消息标记为已读：已读消息直接忽略；成功后本地更新该条 isRead 并重新拉取未读数以刷新角标。
 * @param {object} item 消息列表项
 */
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

/**
 * 一键全部已读：调用后端批量已读接口，成功后把抽屉内所有消息标记已读并将未读角标清零。
 */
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

/**
 * 关闭消息抽屉并跳转到消息中心完整页面。
 */
function goMessageCenter() {
  messageDrawer.open = false;
  router.push('/message');
}

// 租户列表：仅超级管理员在布局挂载时加载，用于顶栏租户切换下拉框。
const tenants = ref([]);
// 当前租户 ID：从 localStorage 读取，默认 1（平台默认租户），决定后续请求的 X-Tenant-Id 请求头。
const currentTenantId = ref(Number(localStorage.getItem(TENANT_ID_KEY)) || 1);
// 租户下拉选项：将租户记录映射为“名称（编码）”格式的 options 数据。
const tenantOptions = computed(() =>
  tenants.value.map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })),
);

/**
 * 加载可切换的租户列表（最多 200 条）。
 * 仅超级管理员有权限且界面展示切换器；请求失败时降级为空列表，不影响布局其他功能。
 */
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

/**
 * 切换当前租户：更新本地状态与 localStorage 中的租户 ID，然后整页刷新，
 * 使所有已注册动态路由、权限菜单与业务数据按新租户上下文重新加载（避免残留上一租户的内存状态）。
 * @param {number} value 目标租户 ID
 */
function onTenantChange(value) {
  currentTenantId.value = value;
  localStorage.setItem(TENANT_ID_KEY, String(value));
  window.location.reload();
}

// 在线心跳定时器句柄与间隔：页面保持打开时每分钟刷新一次在线会话活跃时间，关闭页面后自动停止。
let onlineHeartbeatTimer = null;
// 心跳间隔（毫秒）：60 秒一次，小于后端默认 30 分钟的在线活跃窗口，确保在线状态持续有效。
const ONLINE_HEARTBEAT_INTERVAL_MS = 60 * 1000;

// 启动在线心跳：挂载后立即发送一次心跳刷新活跃时间，并建立定时器；请求失败静默忽略不干扰正常操作。
function startOnlineHeartbeat() {
  if (onlineHeartbeatTimer) {
    return;
  }
  if (userStore.accessToken) {
    heartbeat().catch(() => {
      // 心跳失败由请求拦截器处理登录失效场景，此处静默忽略网络抖动。
    });
  }
  onlineHeartbeatTimer = setInterval(() => {
    if (!userStore.accessToken) {
      return;
    }
    heartbeat().catch(() => {
      // 静默忽略心跳异常，等待下一轮重试。
    });
  }, ONLINE_HEARTBEAT_INTERVAL_MS);
}

// 停止在线心跳：清除定时器并释放句柄，用于布局卸载或退出登录时避免后台继续请求。
function stopOnlineHeartbeat() {
  if (onlineHeartbeatTimer) {
    clearInterval(onlineHeartbeatTimer);
    onlineHeartbeatTimer = null;
  }
}

// 布局挂载：建立实时通知连接、启动在线心跳、加载租户选项，并绑定菜单搜索框外部点击关闭监听。
onMounted(() => {
  notificationStore.connect();
  startOnlineHeartbeat();
  // 每次进入后台布局强制刷新当前租户品牌配置，保证租户切换或保存品牌后左上角 Logo 与名称准确。
  brandingStore.load(true);
  loadTenants();
  document.addEventListener('click', handleDocumentClick);
  window.addEventListener('resize', updateRouteTabScrollState);
  scrollActiveTabIntoView();
  // 登录接口在密码过期/首次登录等场景会写入该标记，这里读取后立即清除，防止刷新后重复弹窗。
  if (localStorage.getItem('lunarxanadu_force_password_change') === '1') {
    localStorage.removeItem('lunarxanadu_force_password_change');
    openChangePassword();
  }
});

// 布局卸载：停止在线心跳、断开实时通知长连接、移除全局监听，释放网络与重试定时器资源。
onUnmounted(() => {
  stopOnlineHeartbeat();
  notificationStore.disconnect();
  document.removeEventListener('click', handleDocumentClick);
  window.removeEventListener('resize', updateRouteTabScrollState);
});

// 历史打开页面标签的本地存储键名，刷新或重新进入系统后仍可展示最近访问过的功能页面
const HISTORY_STORAGE_KEY = 'lunarxanadu_route_history';
// 历史打开页面标签列表：每项保存 path 与访问时标题，当前激活项由 route.path 计算
const historyTabs = ref([]);
// 菜单搜索输入关键字
const menuSearchKeyword = ref('');
// 菜单搜索下拉面板是否展开
const menuSearchOpen = ref(false);
// 菜单搜索框 DOM 引用：用于判断点击是否发生在搜索框外部以关闭下拉面板
const menuSearchBoxRef = ref(null);
// 历史打开记录标签栏 DOM 引用：用于在新增标签或切换页面时自动横向滚动使当前标签保持可见
const routeTabsBarRef = ref(null);
// 历史标签栏左右滚动按钮可用状态：根据当前滚动位置与总宽度实时计算
const canScrollTabsLeft = ref(false);
const canScrollTabsRight = ref(false);

// 从 localStorage 读取历史打开页面记录，过滤非法结构；存储损坏时安全降级为空数组
function loadHistoryTabs() {
  try {
    const raw = localStorage.getItem(HISTORY_STORAGE_KEY);
    const parsed = raw ? JSON.parse(raw) : [];
    if (!Array.isArray(parsed)) return [];
    return parsed
      .filter((item) => item && typeof item.path === 'string' && item.path.startsWith('/'))
      .map((item) => ({ path: item.path, title: typeof item.title === 'string' ? item.title : item.path }))
      .slice(-20);
  } catch {
    return [];
  }
}

// 持久化历史打开页面标签列表，限制最多保留最近 20 条
function saveHistoryTabs() {
  try {
    localStorage.setItem(HISTORY_STORAGE_KEY, JSON.stringify(historyTabs.value.slice(-20)));
  } catch {
    // 隐私模式或配额不足时忽略写入异常
  }
}

// 递归按路径查找菜单节点，用于历史标签与菜单搜索展示当前权限下的最新菜单名称与图标
function findMenuNodeByPath(menus, path) {
  for (const menu of menus || []) {
    if (menu.path === path) {
      return menu;
    }
    if (menu.children?.length) {
      const found = findMenuNodeByPath(menu.children, path);
      if (found) {
        return found;
      }
    }
  }
  return null;
}

// 收集当前用户可访问的页面菜单路径集合，用于过滤历史记录中已无权限的旧标签
function collectAccessiblePagePaths(menus, result = new Set()) {
  for (const menu of menus || []) {
    if (menu.type === 2 && menu.path) {
      result.add(menu.path);
    }
    if (menu.children?.length) {
      collectAccessiblePagePaths(menu.children, result);
    }
  }
  return result;
}

// 初始化历史标签：仅保留当前用户仍有权限访问的页面记录，并写入当前路由
historyTabs.value = loadHistoryTabs().filter((tab) =>
  collectAccessiblePagePaths(userStore.menus).has(tab.path),
);

// 根据标签路径计算展示名称：优先按菜单国际化 key 翻译，其次使用菜单原始名称或记录标题
function getHistoryTabTitle(tab) {
  const menu = findMenuNodeByPath(userStore.menus, tab.path);
  const fallback = menu?.name || tab.title || tab.path;
  return localeStore.t(`menu.${tab.path}`, fallback);
}

// 记录当前打开页面的历史标签：已存在则更新标题并保留原位，不存在则追加到末尾并持久化
function addHistoryTab(path) {
  if (!path || path === '/login' || path === '/404') return;
  const title = route.meta?.title || path;
  const existing = historyTabs.value.find((tab) => tab.path === path);
  if (existing) {
    existing.title = title;
  } else {
    historyTabs.value.push({ path, title });
    if (historyTabs.value.length > 20) {
      historyTabs.value = historyTabs.value.slice(-20);
    }
  }
  saveHistoryTabs();
}

/**
 * 将当前激活的历史标签滚动到可视区域内：当标签数量超出标签栏宽度时，
 * 自动向右滚动保证新打开的页面标签和当前页面标签始终可见，避免被隐藏在滚动区域外。
 */
function scrollActiveTabIntoView() {
  nextTick(() => {
    const bar = routeTabsBarRef.value;
    if (!bar) return;
    const active = bar.querySelector('.history-tab.is-active');
    if (!active) return;
    const left = active.offsetLeft;
    const right = left + active.offsetWidth;
    if (left < bar.scrollLeft) {
      bar.scrollLeft = Math.max(0, left - 12);
    } else if (right > bar.scrollLeft + bar.clientWidth) {
      bar.scrollLeft = right - bar.clientWidth + 12;
    }
    updateRouteTabScrollState();
  });
}

// 刷新历史标签栏左右滚动按钮状态：滚动位置不在最左/最右时启用对应方向按钮
function updateRouteTabScrollState() {
  const bar = routeTabsBarRef.value;
  if (!bar) {
    canScrollTabsLeft.value = false;
    canScrollTabsRight.value = false;
    return;
  }
  canScrollTabsLeft.value = bar.scrollLeft > 1;
  canScrollTabsRight.value = bar.scrollLeft + bar.clientWidth < bar.scrollWidth - 1;
}

// 点击左右按钮手动滚动历史标签栏：每次滚动可视宽度约 60%，平滑滚动后同步按钮状态
function scrollRouteTabs(direction) {
  const bar = routeTabsBarRef.value;
  if (!bar) return;
  const step = Math.max(180, Math.floor(bar.clientWidth * 0.6));
  bar.scrollBy({ left: direction * step, behavior: 'smooth' });
  window.setTimeout(updateRouteTabScrollState, 320);
}

// 鼠标滚轮在历史标签栏上滚动时转换为横向滚动，方便无需拖拽滚动条即可浏览被遮挡的标签
function onRouteTabsWheel(event) {
  const bar = routeTabsBarRef.value;
  if (!bar || bar.scrollWidth <= bar.clientWidth) return;
  if (Math.abs(event.deltaY) > Math.abs(event.deltaX)) {
    bar.scrollLeft += event.deltaY;
    event.preventDefault();
    updateRouteTabScrollState();
  }
}

// 点击历史标签在当前页面跳转到对应功能页面
function goHistoryTab(tab) {
  if (route.path !== tab.path) {
    router.push(tab.path);
  }
}

// 关闭历史标签：若关闭的是当前页则跳转到相邻标签，全部关闭后回到工作台
function closeHistoryTab(tab) {
  const index = historyTabs.value.findIndex((item) => item.path === tab.path);
  if (index < 0) return;
  historyTabs.value.splice(index, 1);
  saveHistoryTabs();
  if (route.path === tab.path) {
    const nextTab = historyTabs.value[index] || historyTabs.value[index - 1];
    router.push(nextTab ? nextTab.path : '/dashboard');
  }
}

// 菜单搜索候选列表：拍平当前用户可访问的页面菜单，同时记录祖先目录名称支持按目录名检索
const searchableMenus = computed(() => {
  const result = [];
  const walk = (nodes, ancestors = []) => {
    for (const node of nodes || []) {
      if (node.type === 2 && node.path) {
        result.push({
          id: node.id,
          name: node.name,
          path: node.path,
          icon: node.icon,
          ancestors: ancestors.join(' '),
        });
      }
      if (node.children?.length) {
        walk(node.children, [...ancestors, node.name]);
      }
    }
  };
  walk(userStore.menus);
  return result;
});

// 根据搜索关键字实时过滤匹配菜单：匹配菜单名、路由路径或所属目录名称，最多展示 30 条
const menuSearchResults = computed(() => {
  const keyword = menuSearchKeyword.value.trim().toLowerCase();
  if (!keyword) return [];
  return searchableMenus.value
    .filter((item) =>
      [item.name, item.path, item.ancestors].some((text) => String(text || '').toLowerCase().includes(keyword)),
    )
    .slice(0, 30);
});

// 菜单搜索结果显示名称：优先使用国际化翻译后的菜单名
function getMenuSearchTitle(item) {
  return localeStore.t(`menu.${item.path}`, item.name);
}

// 点击菜单搜索结果：清空搜索关键字并关闭下拉，在当前页面跳转到目标功能路由
function goMenuSearchResult(item) {
  menuSearchKeyword.value = '';
  menuSearchOpen.value = false;
  router.push(item.path);
}

// 全局点击监听：点击菜单搜索框以外的区域时收起下拉匹配面板
function handleDocumentClick(event) {
  if (menuSearchBoxRef.value && !menuSearchBoxRef.value.contains(event.target)) {
    menuSearchOpen.value = false;
  }
}

// 监听路由变化：将新访问页面追加到历史标签并关闭菜单搜索下拉
watch(
  () => route.path,
  (path) => {
    addHistoryTab(path);
    menuSearchOpen.value = false;
    mobileMenuOpen.value = false;
    scrollActiveTabIntoView();
  },
  { immediate: true },
);

// 监听手机抽屉展开：自动展开当前页面所在的菜单目录链，保证用户打开抽屉能直接看到当前高亮菜单项。
watch(mobileMenuOpen, (open) => {
  if (!open) return;
  const activeDirs = findActiveDirKeys(userStore.menus, route.path) || [];
  if (activeDirs.length) {
    openKeys.value = Array.from(new Set([...(openKeys.value || []), ...activeDirs]));
  }
});

// 是否启用页面水印：由当前用户资料中的 watermarkEnabled 配置决定。
const watermarkEnabled = computed(() => !!userStore.userInfo?.watermarkEnabled);
// 水印文本：拼接“用户名 · 水印扩展文本”，无用户名时仅展示扩展文本，扩展文本缺省为 LunarXanadu。
const watermarkText = computed(() => {
  const user = userStore.userInfo?.name || userStore.userInfo?.account || '';
  const extra = userStore.userInfo?.watermarkText || 'LunarXanadu';
  return user ? `${user} · ${extra}` : extra;
});

/**
 * 查找当前路由页面在菜单树中的祖先目录 key（格式 dir-<菜单ID>），与 SideMenu 中 a-sub-menu 的 key 规则一致。
 * 用于初始化时只展开当前页面所在的目录链，使系统管理等多级菜单默认保持分组折叠，避免侧边栏过长。
 * @param {Array} menus 菜单树
 * @param {string} targetPath 当前路由路径
 * @param {Array<string>} [trail=[]] 递归过程中的祖先目录 key
 * @returns {Array<string>|null} 祖先目录 key 列表；未命中返回 null
 */
function findActiveDirKeys(menus, targetPath, trail = []) {
  for (const menu of menus || []) {
    if (menu.path === targetPath) {
      return trail;
    }
    if (menu.children?.length) {
      const found = findActiveDirKeys(menu.children, targetPath, [...trail, `dir-${menu.id}`]);
      if (found) {
        return found;
      }
    }
  }
  return null;
}

// 侧边栏初始展开目录：仅展开当前路由所属的目录链，其他业务分组保持折叠。
const openKeys = ref(findActiveDirKeys(userStore.menus, route.path) || []);

/**
 * 侧边栏菜单点击：仅当 key 为以 '/' 开头的路由路径（页面菜单）时执行路由跳转，目录节点 key 不处理。
 * @param {{key: string}} param0 Ant Design 菜单点击事件
 */
function onMenuClick({ key }) {
  if (typeof key === 'string' && key.startsWith('/')) {
    router.push(key);
    // 手机抽屉菜单跳转后立即收起，避免遮挡目标页面内容。
    mobileMenuOpen.value = false;
  }
}

/**
 * 侧边栏响应式断点回调：窗口宽度进入小屏断点（broken=true）时自动收起侧边栏，避免遮挡内容区。
 * @param {boolean} broken 是否触发断点折叠
 */
function onSiderBreakpoint(broken) {
  if (broken) {
    collapsed.value = true;
  }
}

/**
 * 语言下拉菜单点击：根据所选 key（zh-CN / en-US）切换全局语言并持久化。
 * @param {{key: string}} param0 菜单点击事件
 */
function onLocaleClick({ key }) {
  localeStore.setLocale(key);
}

/**
 * 用户下拉菜单点击分发：
 * - changePassword：打开修改密码弹窗；
 * - about：跳转关于项目页面；
 * - logout：弹出二次确认框，确认后断开实时连接、调用后端退出并清理本地状态，最后跳转登录页。
 * @param {{key: string}} param0 菜单点击事件
 */
function onUserMenuClick({ key }) {
  if (key === 'changePassword') {
    openChangePassword();
    return;
  }
  if (key === 'twoFactor') {
    openTotpModal();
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

// 两步验证弹窗状态：enabled 是否已启用、secret/otpauthUri 当前绑定信息、code 用户输入动态码
const totpModal = reactive({ open: false, enabled: false, saving: false, setupLoading: false, secret: '', otpauthUri: '', code: '' });

/**
 * 打开两步验证弹窗并加载当前启用状态；已启用时不允许重新生成密钥，需先输入动态码关闭。
 */
async function openTotpModal() {
  totpModal.open = true;
  totpModal.secret = '';
  totpModal.otpauthUri = '';
  totpModal.code = '';
  try {
    const status = await getTotpStatus();
    totpModal.enabled = !!status?.enabled;
  } catch {
    totpModal.enabled = false;
  }
}

/**
 * 生成两步验证绑定密钥：后端返回 Base32 密钥与 otpauth 地址，用户将其录入认证器后再输入动态码启用。
 */
async function handleTotpSetup() {
  totpModal.setupLoading = true;
  try {
    const data = await setupTotp();
    totpModal.secret = data?.secret || '';
    totpModal.otpauthUri = data?.otpauthUri || '';
    message.success(t('layout.twoFactorSetup', '生成绑定密钥'));
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    totpModal.setupLoading = false;
  }
}

/**
 * 确认两步验证操作：未启用时校验动态码并启用，已启用时校验动态码并关闭；成功后刷新状态。
 */
async function handleTotpOk() {
  const code = totpModal.code.trim();
  if (!/^\d{6}$/.test(code)) {
    message.warning(t('layout.twoFactorCodeRequired', '请输入 6 位动态验证码'));
    return;
  }
  totpModal.saving = true;
  try {
    if (totpModal.enabled) {
      await disableTotp({ code });
      message.success(t('layout.twoFactorDisabled', '未启用两步验证'));
      totpModal.enabled = false;
    } else {
      await enableTotp({ code });
      message.success(t('layout.twoFactorEnabled', '已启用两步验证'));
      totpModal.enabled = true;
    }
    totpModal.code = '';
    totpModal.secret = '';
    totpModal.otpauthUri = '';
    totpModal.open = false;
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    totpModal.saving = false;
  }
}

// 修改密码弹窗状态：open 控制弹窗显隐，saving 控制确定按钮 loading 并防止重复提交。
const passwordModal = reactive({ open: false, saving: false });
// 修改密码表单实例引用：用于提交前 validate 校验与打开时 clearValidate 清空校验状态。
const passwordFormRef = ref();
// 修改密码表单数据：原密码、新密码、确认新密码。
const passwordForm = reactive({
  oldPassword: '',
  newPassword: '',
  confirmPassword: '',
});
// 当前生效的服务端密码策略（公开只读）：用于在修改密码弹窗展示动态规则提示，避免前后端规则理解不一致。
const passwordPolicy = reactive({
  loaded: false,
  minLength: 8,
  requireUppercase: true,
  requireLowercase: true,
  requireDigit: true,
  requireSpecialChar: true,
  historyCount: 5,
  forceChangeOnFirstLogin: true,
});
// 密码策略提示文案：根据服务端返回规则拼接中文/英文提示；未加载或无需限制时返回空字符串。
const passwordPolicyText = computed(() => {
  if (!passwordPolicy.loaded) return '';
  const rules = [];
  if (localeStore.isEnglish) {
    rules.push(`At least ${passwordPolicy.minLength} characters`);
    if (passwordPolicy.requireUppercase) rules.push('uppercase letter');
    if (passwordPolicy.requireLowercase) rules.push('lowercase letter');
    if (passwordPolicy.requireDigit) rules.push('digit');
    if (passwordPolicy.requireSpecialChar) rules.push('special character');
    if (passwordPolicy.historyCount > 0) rules.push(`cannot reuse last ${passwordPolicy.historyCount} passwords`);
    return rules.length ? `Password policy: ${rules.join(', ')}` : '';
  }
  rules.push(`至少 ${passwordPolicy.minLength} 位`);
  if (passwordPolicy.requireUppercase) rules.push('包含大写字母');
  if (passwordPolicy.requireLowercase) rules.push('包含小写字母');
  if (passwordPolicy.requireDigit) rules.push('包含数字');
  if (passwordPolicy.requireSpecialChar) rules.push('包含特殊字符');
  if (passwordPolicy.historyCount > 0) rules.push(`不能与最近 ${passwordPolicy.historyCount} 次密码重复`);
  return rules.length ? `密码策略：${rules.join('、')}` : '';
});

/**
 * 获取当前生效的服务端密码策略并写入提示状态；请求失败保持静默，不阻塞修改密码弹窗打开。
 */
async function loadPasswordPolicy() {
  try {
    const data = await getPasswordPolicy();
    if (!data) return;
    Object.assign(passwordPolicy, {
      loaded: true,
      minLength: Number(data.minLength) > 0 ? Number(data.minLength) : 8,
      requireUppercase: !!data.requireUppercase,
      requireLowercase: !!data.requireLowercase,
      requireDigit: !!data.requireDigit,
      requireSpecialChar: !!data.requireSpecialChar,
      historyCount: Number(data.historyCount) >= 0 ? Number(data.historyCount) : 0,
      forceChangeOnFirstLogin: !!data.forceChangeOnFirstLogin,
    });
  } catch {
    // 策略提示仅用于辅助说明，获取失败不影响用户提交修改密码
  }
}

// 修改密码表单校验规则：原密码/新密码仅校验必填，具体长度与复杂度由后端安全策略统一强制校验并在失败时返回明确提示，确认密码需与新密码一致；文案随语言切换响应式翻译。
const passwordRules = computed(() => ({
  oldPassword: [{ required: true, message: t('layout.oldPasswordRequired'), trigger: 'blur' }],
  newPassword: [{ required: true, message: t('layout.newPasswordRequired'), trigger: 'blur' }],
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

/**
 * 打开修改密码弹窗：清空上一次输入内容，打开弹窗后在下一帧清除表单校验提示（destroy-on-close 重建表单后避免残留）。
 */
function openChangePassword() {
  passwordForm.oldPassword = '';
  passwordForm.newPassword = '';
  passwordForm.confirmPassword = '';
  passwordModal.open = true;
  nextTick(() => passwordFormRef.value?.clearValidate());
  // 打开弹窗时刷新当前服务端密码策略提示，保证运行配置中心修改策略后前端立即同步展示
  loadPasswordPolicy();
}

/**
 * 提交修改密码：先执行表单校验（不通过直接返回），再调用修改密码接口。
 * 修改成功后提示并关闭弹窗，随后断开实时连接、注销当前会话并重置通知仓库，强制用户使用新密码重新登录。
 * 接口异常由响应拦截器提示；finally 复位保存中状态。
 */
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
    // 密码修改成功后旧密码已失效，清除“记住密码”本地加密凭据，避免下次登录自动回填旧密码。
    clearRememberedCredentials();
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
.page-form-button-bar {
  margin-bottom: 12px;
  padding: 10px 14px;
  border: 1px solid #f0f0f0;
  border-radius: 8px;
  background: var(--lx-card-bg, #fff);
}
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
/* 仅去除展开子菜单容器的灰色底色，不覆盖菜单项自身样式，保留菜单项悬停与选中高亮背景 */
.sider-menu :deep(.ant-menu-sub.ant-menu-inline) {
  background: transparent !important;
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
  flex-shrink: 0;
}
/* 租户自定义 Logo 图片：固定 30px 方形区域并等比缩放，避免变形撑开侧栏头部 */
.logo-image {
  width: 30px;
  height: 30px;
  border-radius: 8px;
  object-fit: contain;
  flex-shrink: 0;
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
  flex: 1;
  min-width: 0;
}
.header-right {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-shrink: 0;
}

/* 历史打开记录标签栏容器：固定占满主内容区宽度，左右提供手动滚动按钮 */
.route-tabs-wrapper {
  display: flex;
  align-items: center;
  gap: 4px;
  width: 100%;
  max-width: 100%;
  min-width: 0;
  min-height: 40px;
  padding: 5px 8px;
  box-sizing: border-box;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
  background: var(--lx-header-bg, #ffffff);
  overflow: hidden;
  flex-shrink: 0;
}
.route-tabs-bar {
  position: relative;
  flex: 1;
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 6px;
  overflow-x: auto;
  overflow-y: hidden;
  padding-bottom: 2px;
  scrollbar-width: thin;
  scrollbar-color: rgba(128, 128, 128, 0.4) transparent;
}
.route-tabs-bar::-webkit-scrollbar {
  height: 6px;
}
.route-tabs-bar::-webkit-scrollbar-thumb {
  background: rgba(128, 128, 128, 0.4);
  border-radius: 3px;
}
.route-tabs-nav {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  width: 24px;
  height: 24px;
  padding: 0;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 12px;
  cursor: pointer;
  transition: background-color 0.2s, color 0.2s;
}
.route-tabs-nav:hover:not(:disabled) {
  background: rgba(22, 119, 255, 0.1);
  color: var(--lx-primary);
}
.route-tabs-nav:disabled {
  opacity: 0.3;
  cursor: not-allowed;
}
.history-tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 28px;
  padding: 0 10px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: transparent;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
  font-size: 13px;
  line-height: 28px;
  white-space: nowrap;
  cursor: pointer;
  transition: background-color 0.2s, color 0.2s, border-color 0.2s;
  flex-shrink: 0;
}
.history-tab:hover {
  border-color: rgba(22, 119, 255, 0.4);
  color: var(--lx-primary);
}
.history-tab.is-active {
  border-color: rgba(22, 119, 255, 0.45);
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary);
  font-weight: 600;
}
.history-tab-close {
  font-size: 11px;
  border-radius: 50%;
  padding: 2px;
  color: inherit;
  opacity: 0.65;
}
.history-tab-close:hover {
  background: rgba(128, 128, 128, 0.22);
  opacity: 1;
}

/* 顶部菜单搜索：输入框相对定位，下拉匹配面板悬浮显示并可滚动 */
.header-menu-search {
  position: relative;
  width: 190px;
}
.menu-search-dropdown {
  position: absolute;
  top: calc(100% + 8px);
  right: 0;
  z-index: 1200;
  width: 320px;
  max-width: 80vw;
  max-height: 360px;
  overflow-y: auto;
  padding: 6px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-bg-container, #ffffff);
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.16);
}
.menu-search-empty {
  padding: 18px 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 13px;
  text-align: center;
}
.menu-search-item {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  padding: 8px 10px;
  border: none;
  border-radius: 6px;
  background: transparent;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  font-size: 13px;
  text-align: left;
  cursor: pointer;
}
.menu-search-item:hover {
  background: rgba(22, 119, 255, 0.1);
  color: var(--lx-primary);
}
.menu-search-item-icon {
  flex-shrink: 0;
  font-size: 15px;
}
.menu-search-item-name {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.menu-search-item-path {
  flex-shrink: 0;
  max-width: 140px;
  overflow: hidden;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 12px;
  text-overflow: ellipsis;
  white-space: nowrap;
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
  margin: 6px;
  padding: 10px;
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
/* 手机端抽屉菜单内部样式：纵向撑满抽屉，顶部品牌与关闭按钮、搜索区、可滚动菜单与底部租户切换 */
.mobile-nav-inner {
  display: flex;
  flex-direction: column;
  height: 100%;
  background: var(--lx-sider-bg, #001529);
  color: var(--lx-sider-text, #d9d9d9);
  overflow: hidden;
}
.mobile-nav-header {
  display: flex;
  align-items: center;
  gap: 4px;
  padding-right: 4px;
  flex-shrink: 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.1);
}
.mobile-nav-header .mobile-nav-logo {
  flex: 1;
  min-width: 0;
  padding: 0 14px;
}
.mobile-nav-close {
  flex-shrink: 0;
  color: var(--lx-sider-text, #d9d9d9) !important;
  font-size: 16px;
}
.mobile-nav-search {
  position: relative;
  padding: 10px 12px 6px;
  flex-shrink: 0;
}
.mobile-nav-search :deep(.ant-input-affix-wrapper) {
  background: rgba(255, 255, 255, 0.1);
  border-color: transparent;
}
.mobile-nav-search :deep(.ant-input) {
  background: transparent;
  color: var(--lx-sider-text, #ffffff);
}
.mobile-nav-search :deep(.ant-input::placeholder) {
  color: rgba(255, 255, 255, 0.55);
}
.mobile-nav-search :deep(.ant-input-prefix) {
  color: var(--lx-sider-text, #d9d9d9);
}
.mobile-menu-search-results {
  margin-top: 8px;
  max-height: 220px;
  overflow-y: auto;
  padding: 4px;
  border-radius: 8px;
  background: var(--lx-bg-container, #ffffff);
  box-shadow: 0 8px 24px rgba(0, 0, 0, 0.25);
}
.mobile-menu-search-results .menu-search-item {
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
.mobile-menu-search-results .menu-search-item:hover {
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary);
}
.mobile-sider-menu {
  flex: 1;
  min-height: 0;
  background: transparent !important;
  border-inline-end: none !important;
}
.mobile-nav-footer {
  flex-shrink: 0;
  padding: 10px 12px calc(12px + env(safe-area-inset-bottom, 0px));
  border-top: 1px solid rgba(255, 255, 255, 0.1);
}
.mobile-nav-footer-label {
  margin-bottom: 6px;
  font-size: 12px;
  opacity: 0.78;
}
@media (max-width: 768px) {
  .layout,
  .main-layout {
    height: 100vh;
    height: 100dvh;
  }
  .header {
    height: 52px;
    line-height: 52px;
    padding: 0 6px;
  }
  .header-right {
    gap: 4px;
  }
  .header :deep(.ant-tag) {
    display: none;
  }
  .header-menu-search {
    display: none;
  }
  .header :deep(.header-tenant-switch) {
    display: none;
  }
  .user-name {
    display: inline-block;
    max-width: 72px;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    vertical-align: bottom;
  }
  .logo {
    height: 52px;
    padding: 0 14px;
  }
  .route-tabs-wrapper {
    min-height: 36px;
    padding: 4px 4px;
    gap: 2px;
  }
  .route-tabs-nav {
    width: 20px;
    height: 22px;
  }
  .route-tabs-bar {
    gap: 4px;
  }
  .history-tab {
    height: 26px;
    line-height: 26px;
    padding: 0 8px;
    font-size: 12px;
  }
  .content {
    margin: 0;
    padding: 8px 8px calc(8px + env(safe-area-inset-bottom, 0px));
    border-radius: 0;
  }
  .mobile-nav-inner .logo {
    height: 52px;
  }
}
@media (max-width: 480px) {
  .header-right {
    gap: 2px;
  }
  .user-name {
    max-width: 52px;
  }
  .locale-label {
    display: none;
  }
}
</style>
