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
                <a-menu-item key="changePassword">
                  <KeyOutlined />
                  修改密码
                </a-menu-item>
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

  <a-modal
    v-model:open="passwordModal.open"
    title="修改密码"
    :confirm-loading="passwordModal.saving"
    :width="460"
    destroy-on-close
    @ok="handleChangePasswordOk"
  >
    <a-form ref="passwordFormRef" :model="passwordForm" :rules="passwordRules" layout="vertical">
      <a-form-item label="原密码" name="oldPassword">
        <a-input-password v-model:value="passwordForm.oldPassword" placeholder="请输入原密码" />
      </a-form-item>
      <a-form-item label="新密码" name="newPassword">
        <a-input-password
          v-model:value="passwordForm.newPassword"
          placeholder="8-64 位，包含大小写字母、数字和特殊字符"
        />
      </a-form-item>
      <a-form-item label="确认新密码" name="confirmPassword">
        <a-input-password v-model:value="passwordForm.confirmPassword" placeholder="请再次输入新密码" />
      </a-form-item>
    </a-form>
    <div class="password-tip">修改成功后会自动退出登录，请使用新密码重新登录。</div>
  </a-modal>
</template>

<script setup>
import { nextTick, reactive, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message, Modal } from 'ant-design-vue';
import {
  InfoCircleOutlined,
  KeyOutlined,
  LogoutOutlined,
  MenuFoldOutlined,
  MenuUnfoldOutlined,
  UserOutlined,
} from '@ant-design/icons-vue';
import SideMenu from './SideMenu.vue';
import { useUserStore } from '../stores/user';
import { changePassword } from '../api/auth';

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

const passwordModal = reactive({ open: false, saving: false });
const passwordFormRef = ref();
const passwordForm = reactive({
  oldPassword: '',
  newPassword: '',
  confirmPassword: '',
});

const passwordRules = {
  oldPassword: [{ required: true, message: '请输入原密码', trigger: 'blur' }],
  newPassword: [
    { required: true, message: '请输入新密码', trigger: 'blur' },
    { min: 8, max: 64, message: '密码长度需为 8-64 位', trigger: 'blur' },
  ],
  confirmPassword: [
    { required: true, message: '请再次输入新密码', trigger: 'blur' },
    {
      validator: (_, value) => {
        if (!value) {
          return Promise.resolve();
        }
        return value === passwordForm.newPassword
          ? Promise.resolve()
          : Promise.reject(new Error('两次输入的密码不一致'));
      },
      trigger: 'blur',
    },
  ],
};

function openChangePassword() {
  passwordForm.oldPassword = '';
  passwordForm.newPassword = '';
  passwordForm.confirmPassword = '';
  passwordModal.open = true;
  nextTick(() => passwordFormRef.value?.clearValidate());
}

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
    message.success('密码修改成功，请重新登录');
    passwordModal.open = false;
    await userStore.logout();
    window.location.href = '/login';
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    passwordModal.saving = false;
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
.password-tip {
  color: rgba(0, 0, 0, 0.45);
  font-size: 12px;
}
</style>
