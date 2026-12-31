<!--
  页面说明：系统管理 - 公告通知管理页（src/LunarXanadu.Frontend/src/views/system/notice/index.vue）
  对应后端：Realtime API 的 /system/notices 系列接口（分页列表、创建、更新、删除、发布、关闭）
  核心流程：按标题/内容关键字、类型与发布状态分页筛选公告；新增/编辑弹窗维护标题、类型、正文与置顶；
           草稿或已关闭的公告可编辑/发布，已发布公告可关闭；支持删除并展示置顶标记。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按标题/内容关键字、公告类型与发布状态筛选；新增按钮位于表格工具栏左侧并受 system:notice:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="公告标题 / 内容"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.type"
            placeholder="公告类型"
            allow-clear
            style="width: 130px"
            :options="typeOptions"
          />
          <a-select
            v-model:value="query.status"
            placeholder="发布状态"
            allow-clear
            style="width: 130px"
            :options="statusOptions"
          />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            {{ t('common.search') }}
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.reset') }}
          </a-button>
        </div>
      </div>

      <!-- 公告分页表格：标题列附带置顶标签，展示类型、状态、内容摘要、发布人/发布时间与创建时间，操作列按权限和状态显示 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1150 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button
            v-if="can('system:notice:create')"
            type="primary"
            data-testid="notice-create"
            @click="openCreate"
          >
            <template #icon><PlusOutlined /></template>
            新增公告
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'title'">
            <span class="notice-title">{{ record.title }}</span>
            <a-tag v-if="record.isPinned" color="orange" style="margin-left: 6px">置顶</a-tag>
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="record.type === 2 ? 'purple' : 'blue'">
              {{ typeLabel(record.type) }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="statusColor(record.status)">{{ statusLabel(record.status) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'publishTime'">
            {{ formatTime(record.publishTime) }}
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <!-- 查看公告的业务关联详情（发布消息、附件与打印记录） -->
              <a-button
                type="link"
                size="small"
                data-testid="notice-association"
                @click="openAssociation(record)"
              >
                关联
              </a-button>
              <a-button
                v-if="can('system:notice:update') && record.status !== 1"
                type="link"
                size="small"
                @click="openEdit(record)"
              >
                {{ t('common.edit') }}
              </a-button>
              <a-button
                v-if="can('system:notice:publish') && record.status !== 1"
                type="link"
                size="small"
                @click="handlePublish(record)"
              >
                发布
              </a-button>
              <a-button
                v-if="can('system:notice:publish') && record.status === 1"
                type="link"
                size="small"
                @click="handleClose(record)"
              >
                关闭
              </a-button>
              <a-button
                v-if="can('system:notice:delete')"
                type="link"
                size="small"
                danger
                @click="handleDelete(record)"
              >
                {{ t('common.delete') }}
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 公告编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，维护公告标题、类型（通知/公告）、正文内容与是否置顶 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增公告' : '编辑公告'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="16" :md="12" :lg="12">
            <a-form-item label="公告标题" name="title">
              <a-input v-model:value="form.title" :maxlength="128" placeholder="请输入公告标题" data-testid="notice-title" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="8" :md="6" :lg="6">
            <a-form-item label="类型" name="type">
              <a-select v-model:value="form.type" :options="typeOptions" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="8" :md="6" :lg="6">
            <a-form-item label="是否置顶" name="isPinned">
              <a-switch v-model:checked="form.isPinned" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="公告内容" name="content">
              <a-textarea
                v-model:value="form.content"
                :rows="6"
                :maxlength="4000"
                show-count
                placeholder="请输入公告内容"
                data-testid="notice-content"
              />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 业务关联详情弹窗：按公告 ID 聚合展示发布消息、关联附件与打印记录 -->
    <biz-association-modal
      v-model:open="assoc.open"
      :biz-type="assoc.bizType"
      :biz-id="assoc.bizId"
    />
  </div>
</template>

<script setup>
// ===== 脚本逻辑：公告分页管理、草稿编辑与发布/关闭状态流转 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  closeNotice,
  createNotice,
  deleteNotice,
  getNotices,
  publishNotice,
  updateNotice,
} from '../../../api/realtime';
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 公告列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页公告列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配标题/内容，type 为公告类型，status 为发布状态
const query = reactive({ keyword: '', type: undefined, status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 公告类型选项：1=通知、2=公告
// 选项由公共字典 notice_type 动态加载，数组内容为接口失败时的兜底选项
const typeOptions = useDictOptions('notice_type', [
  { value: 1, label: '通知' },
  { value: 2, label: '公告' },
], { valueType: 'number' });
// 发布状态选项：0=草稿、1=已发布、2=已关闭
// 选项由公共字典 notice_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('notice_status', [
  { value: 0, label: '草稿' },
  { value: 1, label: '已发布' },
  { value: 2, label: '已关闭' },
], { valueType: 'number' });

// 将公告类型码翻译为字典标签（通知/公告），字典未加载或未匹配时回退为内置文案
function typeLabel(type) {
  return typeOptions.find((item) => item.value === Number(type))?.label || (Number(type) === 2 ? '公告' : '通知');
}
// 将发布状态码翻译为字典标签（草稿/已发布/已关闭），字典未加载或未匹配时回退为内置文案，未知状态返回“未知”
function statusLabel(status) {
  return statusOptions.find((item) => item.value === Number(status))?.label || { 0: '草稿', 1: '已发布', 2: '已关闭' }[status] || '未知';
}
// 返回发布状态对应的标签颜色：草稿默认灰、已发布绿色、已关闭红色
function statusColor(status) {
  return { 0: 'default', 1: 'green', 2: 'red' }[status] || 'default';
}

// 表格列定义：公告标题、类型、状态、内容、发布人、发布时间、创建时间与固定右侧操作列
const columns = [
  { title: '公告标题', dataIndex: 'title', key: 'title', width: 250, ellipsis: true },
  { title: '类型', dataIndex: 'type', key: 'type', width: 90 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 100 },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '发布人', dataIndex: 'publishBy', key: 'publishBy', width: 110 },
  { title: '发布时间', dataIndex: 'publishTime', key: 'publishTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 210, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 公告表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认公告表单：默认类型为通知、不置顶，供新增和复位使用
const emptyForm = () => ({ title: '', type: 1, content: '', isPinned: false });
// 公告新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：公告标题与公告内容必填，失焦触发
const rules = {
  title: [{ required: true, message: '请输入公告标题', trigger: 'blur' }],
  content: [{ required: true, message: '请输入公告内容', trigger: 'blur' }],
};

// 分页加载公告：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getNotices({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      type: query.type ?? undefined,
      status: query.status ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载公告列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字、类型与状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.type = undefined;
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 以默认空白表单打开新增公告弹窗，并清空编辑目标 ID
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 将公告行数据回填到表单并切换编辑模式（仅非已发布公告可编辑）
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    title: record.title,
    type: record.type,
    content: record.content || '',
    isPinned: !!record.isPinned,
  });
  modal.open = true;
}

// 保存公告：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  // 组装提交数据：标题与正文去除首尾空白后提交
  const payload = {
    title: form.title.trim(),
    type: form.type,
    content: form.content.trim(),
    isPinned: form.isPinned,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createNotice(payload);
      message.success('新增成功');
    } else {
      await updateNotice(modal.editingId, payload);
      message.success('修改成功');
    }
    modal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}

// 发布公告：调用发布接口把草稿或已关闭公告置为已发布，成功后刷新列表
async function handlePublish(record) {
  try {
    await publishNotice(record.id);
    message.success('发布成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 关闭公告：调用关闭接口让已发布公告下线，成功后刷新列表
async function handleClose(record) {
  try {
    await closeNotice(record.id);
    message.success('已关闭');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 删除公告：二次确认后调用删除接口并刷新列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除公告「${record.title}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteNotice(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 业务关联详情弹窗状态：open 控制显隐，bizType 固定为 notice，bizId 为当前公告主键
const assoc = reactive({ open: false, bizType: 'notice', bizId: null });
// 打开公告的业务关联详情弹窗，展示发布消息、关联附件与打印记录
function openAssociation(record) {
  assoc.bizType = 'notice';
  assoc.bizId = record.id;
  assoc.open = true;
}

// 页面挂载后加载第一页公告列表
onMounted(loadData);
</script>

<style scoped>
.notice-title {
  font-weight: 500;
}
</style>
