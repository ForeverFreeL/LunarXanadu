<template>
  <a-layout class="layout">
    <a-layout-sider v-model:collapsed="collapsed" :trigger="null" collapsible :width="232" theme="dark">
      <div class="logo" @click="router.push('/dashboard')">
        <span class="logo-mark">L</span>
        <span v-if="!collapsed" class="logo-text">LunarXanadu</span>
      </div>
      <a-menu
        theme="dark"
        mode="inline"
        :selected-keys="[route.path]"
        :open-keys="openKeys"
        @update:open-keys="(keys) => (openKeys = keys)"
        @click="onMenuClick"
      >
        <SideMenu :menus="userStore.menus" />
      </a-menu>
    </a-layout-sider>

    <a-layout>
      <a-layout-header class="header">
        <div class="header-left">
          <a-button type="text" class="collapse-btn" @click="collapsed = !collapsed">
            <MenuUnfoldOutlined v-if="collapsed" />
            <MenuFoldOutlined v-else />
          </a-button>
          <a-breadcrumb>
            <a-breadcrumb-item>LunarXanadu</a-breadcrumb-item>
            <a-breadcrumb-item>{{ route.meta.title || '工作台' }}</a-breadcrumb-item>
          </a-breadcrumb>
        </div>
        <div class="header-right">
          <a-tag color="blue">
            {{ userStore.userInfo?.isSuperAdmin ? '超级管理员' : userStore.userInfo?.roles?.[0]?.name || '普通用户' }}
          </a-tag>
          <a-dropdown>
            <span class="user-trigger">
              <UserOutlined />
              <span>{{ userStore.userInfo?.name || userStore.userInfo?.account || '用户' }}</span>
            </span>
            <template #overlay>
              <a-menu @click="onUserMenuClick">
                <a-menu-item key="about">
                  <InfoCircleOutlined />
                  关于项目
                </a-menu-item>
                <a-menu-item key="logout">
                  <LogoutOutlined />
                  退出登录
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
</template>

<script setup>
import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { Modal } from 'ant-design-vue';
import {
  InfoCircleOutlined,
  LogoutOutlined,
  MenuFoldOutlined,
  MenuUnfoldOutlined,
  UserOutlined,
} from '@ant-design/icons-vue';
import SideMenu from './SideMenu.vue';
import { useUserStore } from '../stores/user';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const collapsed = ref(false);

function collectDirKeys(menus, result = []) {
  for (const menu of menus || []) {
    if (menu.children?.length) {
      result.push(`dir-${menu.id}`);
      collectDirKeys(menu.children, result);
    }
  }
  return result;
}

const openKeys = ref(collectDirKeys(userStore.menus));

function onMenuClick({ key }) {
  if (typeof key === 'string' && key.startsWith('/')) {
    router.push(key);
  }
}

function onUserMenuClick({ key }) {
  if (key === 'about') {
    router.push('/about');
    return;
  }
  if (key === 'logout') {
    Modal.confirm({
      title: '确认退出登录？',
      content: '退出后将清除本地登录状态。',
      okText: '退出',
      cancelText: '取消',
      onOk: async () => {
        await userStore.logout();
        window.location.href = '/login';
      },
    });
  }
}
</script>

<style scoped>
.layout {
  min-height: 100vh;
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
  background: #1677ff;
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
}
.header {
  height: 56px;
  line-height: 56px;
  padding: 0 20px 0 8px;
  background: #fff;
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
  gap: 12px;
}
.collapse-btn {
  font-size: 18px;
}
.user-trigger {
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: rgba(0, 0, 0, 0.88);
}
.content {
  margin: 16px;
  padding: 16px;
  background: #fff;
  border-radius: 8px;
  overflow: auto;
}
</style>
