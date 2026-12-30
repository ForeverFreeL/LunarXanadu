<template>
  <div data-testid="contacts-page">
    <a-card class="page-card" :bordered="false" title="企业通讯录">
      <a-alert
        show-icon
        type="info"
        :message="`钉钉：${status.dingTalkEnabled ? (status.dingTalkConfigured ? '已启用并配置' : '已启用但未配置凭证') : '未启用'}；企业微信：${status.weComEnabled ? (status.weComConfigured ? '已启用并配置' : '已启用但未配置凭证') : '未启用'}`"
        description="配置 DingTalk / WeCom 凭证后可拉取真实通讯录（部门+成员），并同步为本地机构与用户（自动生成 dd_ / wc_ 前缀账号）。"
      />
      <div class="toolbar" style="margin-top: 16px">
        <div class="toolbar-left">
          <a-radio-group v-model:value="provider" option-type="button">
            <a-radio-button value="dingtalk">钉钉</a-radio-button>
            <a-radio-button value="wecom">企业微信</a-radio-button>
          </a-radio-group>
          <a-button type="primary" :loading="loading" data-testid="contacts-load" @click="loadContacts">加载通讯录</a-button>
          <a-button v-if="can('system:integration:manage')" :loading="syncing" data-testid="contacts-sync" @click="handleSync">同步到本地</a-button>
        </div>
      </div>
      <a-alert v-if="syncResult" type="success" show-icon :message="syncResult.message" style="margin-bottom: 12px" />
    </a-card>

    <a-card class="page-card" :bordered="false" :title="`部门（${contacts.departments.length}）`">
      <a-table row-key="id" size="small" :columns="departmentColumns" :data-source="contacts.departments" :pagination="false" :loading="loading" />
    </a-card>

    <a-card class="page-card" :bordered="false" :title="`成员（${contacts.users.length}）`">
      <a-table row-key="userId" size="small" :columns="userColumns" :data-source="contacts.users" :pagination="{ pageSize: 10 }" :loading="loading" :scroll="{ x: 800 }">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'departmentIds'">{{ (record.departmentIds || []).join(', ') }}</template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { fetchContacts, getContactsStatus, syncContacts } from '../../../api/operations';
import { useUserStore } from '../../../stores/user';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const provider = ref('dingtalk');
const loading = ref(false);
const syncing = ref(false);
const status = reactive({ dingTalkEnabled: false, dingTalkConfigured: false, weComEnabled: false, weComConfigured: false });
const contacts = reactive({ departments: [], users: [] });
const syncResult = ref(null);
const departmentColumns = [
  { title: '部门ID', dataIndex: 'id', key: 'id', width: 140 },
  { title: '部门名称', dataIndex: 'name', key: 'name' },
  { title: '上级ID', dataIndex: 'parentId', key: 'parentId', width: 140 },
];
const userColumns = [
  { title: '成员ID', dataIndex: 'userId', key: 'userId', width: 160 },
  { title: '姓名', dataIndex: 'name', key: 'name', width: 140 },
  { title: '手机号', dataIndex: 'mobile', key: 'mobile', width: 140 },
  { title: '邮箱', dataIndex: 'email', key: 'email', width: 180 },
  { title: '部门', key: 'departmentIds' },
];

async function loadStatus() {
  try {
    Object.assign(status, (await getContactsStatus()) || {});
  } catch {
    // 错误提示由拦截器处理。
  }
}
async function loadContacts() {
  loading.value = true;
  syncResult.value = null;
  try {
    const data = await fetchContacts(provider.value);
    contacts.departments = data.departments || [];
    contacts.users = data.users || [];
    message.success(`已加载 ${contacts.departments.length} 个部门，${contacts.users.length} 个成员`);
  } catch {
    contacts.departments = [];
    contacts.users = [];
  } finally {
    loading.value = false;
  }
}
async function handleSync() {
  syncing.value = true;
  try {
    syncResult.value = await syncContacts(provider.value);
    message.success('同步成功');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    syncing.value = false;
  }
}

onMounted(loadStatus);
</script>
