<!--
  页面说明：企业通讯录对接页（system/contacts）。
  对应后端：ContactsController（接口封装在 src/api/operations 的 getContactsStatus/fetchContacts/syncContacts）。
  核心流程：页面加载时读取钉钉/企业微信的启用与凭证配置状态；选择服务商后点击“加载通讯录”拉取远程部门与成员列表，
  点击“同步到本地”将远程通讯录落库为本地机构与用户（自动生成 dd_ / wc_ 前缀账号），并展示同步结果提示。
-->
<template>
  <div data-testid="contacts-page">
    <a-card class="page-card" :bordered="false" title="企业通讯录">
      <!-- 集成状态提示：根据后端状态拼出钉钉/企业微信是否启用、是否已配置凭证 -->
      <a-alert
        show-icon
        type="info"
        :message="`钉钉：${status.dingTalkEnabled ? (status.dingTalkConfigured ? '已启用并配置' : '已启用但未配置凭证') : '未启用'}；企业微信：${status.weComEnabled ? (status.weComConfigured ? '已启用并配置' : '已启用但未配置凭证') : '未启用'}`"
        description="配置 DingTalk / WeCom 凭证后可拉取真实通讯录（部门+成员），并同步为本地机构与用户（自动生成 dd_ / wc_ 前缀账号）。"
      />
      <!-- 服务商筛选区：切换钉钉/企业微信服务商，加载与同步按钮统一放在下方表格工具栏左侧 -->
      <div class="toolbar" style="margin-top: 16px">
        <div class="toolbar-left">
          <a-radio-group v-model:value="provider" option-type="button">
            <a-radio-button value="dingtalk">钉钉</a-radio-button>
            <a-radio-button value="wecom">企业微信</a-radio-button>
          </a-radio-group>
        </div>
      </div>
      <!-- 同步结果提示：展示最近一次同步返回的部门/成员处理统计信息 -->
      <a-alert v-if="syncResult" type="success" show-icon :message="syncResult.message" style="margin-bottom: 12px" />
    </a-card>

    <!-- 远程部门列表区：不分页展示拉取到的全部部门及其上级部门 ID -->
    <a-card class="page-card" :bordered="false" :title="`部门（${contacts.departments.length}）`">
      <app-data-table @refresh="loadContacts" row-key="id" size="small" :columns="departmentColumns" :data-source="contacts.departments" :pagination="false" :loading="loading">
        <!-- 页面级通讯录操作按钮：加载远程通讯录与按权限同步到本地，作用于部门及成员两张表格 -->
        <template #toolbar-buttons>
          <a-button type="primary" :loading="loading" data-testid="contacts-load" @click="loadContacts">加载通讯录</a-button>
          <a-button v-if="can('system:integration:manage')" :loading="syncing" data-testid="contacts-sync" @click="handleSync">同步到本地</a-button>
        </template>
      </app-data-table>
    </a-card>

    <!-- 远程成员列表区：分页展示成员信息，部门列将数组形式的 departmentIds 拼接为逗号分隔文本 -->
    <a-card class="page-card" :bordered="false" :title="`成员（${contacts.users.length}）`">
      <app-data-table @refresh="loadContacts" row-key="userId" size="small" :columns="userColumns" :data-source="contacts.users" :pagination="{ pageSize: 10 }" :loading="loading" :scroll="{ x: 800 }">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'departmentIds'">{{ (record.departmentIds || []).join(', ') }}</template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { fetchContacts, getContactsStatus, syncContacts } from '../../../api/operations';
import { useUserStore } from '../../../stores/user';

const userStore = useUserStore();
// 权限判断工具：本地同步按钮需 system:integration:manage 权限
const can = (code) => userStore.hasPermission(code);

// 当前选择的通讯录服务商：dingtalk（钉钉）或 wecom（企业微信）
const provider = ref('dingtalk');
// 远程通讯录加载中标志，控制加载按钮与部门/成员表格的 loading 状态
const loading = ref(false);
// 同步到本地处理中标志，防止重复点击同步按钮
const syncing = ref(false);
// 后端返回的集成状态：各服务商是否启用、是否已配置凭证
const status = reactive({ dingTalkEnabled: false, dingTalkConfigured: false, weComEnabled: false, weComConfigured: false });
// 拉取到的远程通讯录：departments 部门数组、users 成员数组
const contacts = reactive({ departments: [], users: [] });
// 同步接口返回结果：包含 message 等统计文案，为空时不展示结果提示
const syncResult = ref(null);
// 部门表格列定义：部门 ID、名称、上级部门 ID
const departmentColumns = [
  { title: '部门ID', dataIndex: 'id', key: 'id', width: 140 },
  { title: '部门名称', dataIndex: 'name', key: 'name' },
  { title: '上级ID', dataIndex: 'parentId', key: 'parentId', width: 140 },
];
// 成员表格列定义：成员 ID、姓名、手机号、邮箱、所属部门
const userColumns = [
  { title: '成员ID', dataIndex: 'userId', key: 'userId', width: 160 },
  { title: '姓名', dataIndex: 'name', key: 'name', width: 140 },
  { title: '手机号', dataIndex: 'mobile', key: 'mobile', width: 140 },
  { title: '邮箱', dataIndex: 'email', key: 'email', width: 180 },
  { title: '部门', key: 'departmentIds' },
];

// 读取钉钉/企业微信集成状态，回填顶部提示条所需的启用与凭证配置标记
async function loadStatus() {
  try {
    Object.assign(status, (await getContactsStatus()) || {});
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 向当前选中的服务商拉取远程通讯录：成功后填充部门/成员并提示数量，失败时清空旧数据避免误展示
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
// 将当前服务商的远程通讯录同步为本地机构与用户，并保存返回的同步结果用于页面提示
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

// 页面加载时查询集成配置状态，决定顶部提示内容的展示
onMounted(loadStatus);
</script>
