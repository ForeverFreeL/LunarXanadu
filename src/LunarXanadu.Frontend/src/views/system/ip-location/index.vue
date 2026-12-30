<!--
  页面说明：系统管理 - IP 归属地库管理页（src/LunarXanadu.Frontend/src/views/system/ip-location/index.vue）
  对应后端：Operations API 的 /system/ip-locations 系列接口（分页列表、新增、更新、删除、单 IP 查询）
  核心流程：顶部输入单个 IPv4 地址即时查询归属地；下方按关键字/状态分页维护 CIDR 网段库；
           新增/编辑弹窗校验必填项后按模式调用创建或更新接口；操作按钮由 system:ip-location:* 权限码控制。
-->
<template>
  <div>
    <!-- IP 归属地即时查询区：输入单个 IPv4 地址，由后端按最长前缀匹配 CIDR 网段返回归属地与运营商 -->
    <a-card class="page-card" :bordered="false" title="IP 归属地查询">
      <div class="lookup-row">
        <a-input
          v-model:value="lookupIp"
          placeholder="输入 IPv4 地址，例如 192.168.1.10"
          allow-clear
          style="width: 280px"
          data-testid="ip-location-lookup-input"
          @press-enter="handleLookup"
        />
        <a-button type="primary" :loading="lookupLoading" data-testid="ip-location-lookup-btn" @click="handleLookup">
          查询
        </a-button>
      </div>
      <!-- 查询结果提示：found 为真时展示归属地/运营商/匹配网段，否则提示未命中 -->
      <div v-if="lookupResult" class="lookup-result" data-testid="ip-location-lookup-result">
        <a-alert
          :type="lookupResult.found ? 'success' : 'warning'"
          show-icon
          :message="lookupResult.found ? `归属地：${lookupResult.location}${lookupResult.isp ? `（${lookupResult.isp}）` : ''}` : '未找到匹配的 IP 段'"
          :description="lookupResult.found ? `IP：${lookupResult.ip}，匹配网段：${lookupResult.cidr}` : `IP：${lookupResult.ip}`"
        />
      </div>
    </a-card>

    <!-- IP 网段列表区：筛选、分页维护用于归属地查询的 CIDR 网段数据 -->
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字/状态筛选；新增 IP 段按钮位于表格工具栏左侧并受 system:ip-location:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="CIDR / 归属地 / 运营商 / 备注"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.status" placeholder="状态" allow-clear style="width: 120px" :options="statusOptions" />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            查询
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            重置
          </a-button>
        </div>
      </div>

      <!-- 网段数据表格：展示 CIDR、归属地、运营商、状态、备注与创建时间，操作列按权限显示编辑/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:ip-location:create')" type="primary" data-testid="ip-location-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增 IP 段
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:ip-location:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:ip-location:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑 IP 段弹窗：宽度加宽至 1160px 并使用响应式栅格，同一表单按 modal.mode 区分创建或更新，CIDR 与归属地为必填 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增 IP 段' : '编辑 IP 段'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="CIDR 网段" name="cidr">
              <a-input v-model:value="form.cidr" placeholder="例如 203.0.113.0/24" data-testid="ip-location-cidr" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="归属地" name="location">
              <a-input v-model:value="form.location" :maxlength="128" placeholder="例如 浙江杭州" data-testid="ip-location-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="运营商" name="isp">
              <a-input v-model:value="form.isp" :maxlength="64" placeholder="选填，例如 电信" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="256" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：IP 归属地即时查询与 CIDR 网段库的分页增删改 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createIpLocation,
  deleteIpLocation,
  getIpLocations,
  lookupIpLocation,
  updateIpLocation,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 网段列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页 IP 网段列表数据，由 loadData 按分页和筛选条件请求后端获得
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配 CIDR/归属地/运营商/备注，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 状态选项：1=启用、0=禁用，列表筛选与编辑表单共用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
// 网段列表列定义：CIDR、归属地、运营商、状态、备注、创建时间与固定右侧操作列
const columns = [
  { title: 'CIDR 网段', dataIndex: 'cidr', key: 'cidr', width: 180 },
  { title: '归属地', dataIndex: 'location', key: 'location', width: 180 },
  { title: '运营商', dataIndex: 'isp', key: 'isp', width: 120 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 85 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

// 分页加载 IP 网段：携带当前页码、每页条数和筛选条件，空关键字/未选状态转 undefined 避免误过滤，异常由拦截器统一提示
async function loadData() {
  loading.value = true;
  try {
    // 组装查询参数：页码与每页条数来自分页状态，keyword、status 为空时不传
    const data = await getIpLocations({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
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

// 表格分页变化时同步页码与每页条数，并按新分页重新加载数据
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或输入框回车：回到第一页后按当前筛选条件重新加载
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字和状态筛选并回到第一页，恢复默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 顶部即时查询输入的 IPv4 地址
const lookupIp = ref('');
// 归属地即时查询请求中标记，用于查询按钮 loading 与防重复提交
const lookupLoading = ref(false);
// 最近一次归属地查询响应（含 found/ip/location/isp/cidr），null 表示尚未查询或查询失败
const lookupResult = ref(null);
// 即时查询归属地：校验输入非空后以 trim 后的 IP 调用后端匹配接口，失败时清空结果由拦截器提示
async function handleLookup() {
  // 空输入直接拦截，避免发出无意义请求
  if (!lookupIp.value.trim()) {
    message.warning('请输入 IP 地址');
    return;
  }
  lookupLoading.value = true;
  try {
    // 请求最长前缀匹配结果并保存，供下方提示条展示归属地、运营商和匹配网段
    lookupResult.value = await lookupIpLocation(lookupIp.value.trim());
  } catch {
    lookupResult.value = null;
  } finally {
    lookupLoading.value = false;
  }
}

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 新增/编辑表单实例引用，提交前用于执行 validate 校验
const formRef = ref();
// 生成默认表单值：状态默认启用，供新增打开弹窗和保存后复位使用
const emptyForm = () => ({ cidr: '', location: '', isp: '', status: 1, remark: '' });
// 新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：CIDR 网段与归属地为必填项，失焦时触发校验
const rules = {
  cidr: [{ required: true, message: '请输入 CIDR 网段', trigger: 'blur' }],
  location: [{ required: true, message: '请输入归属地', trigger: 'blur' }],
};

// 以默认空白表单打开新增弹窗，并清空编辑目标 ID
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 将表格行数据回填到表单并切换为编辑模式，可选字段空值归一为空字符串
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    cidr: record.cidr,
    location: record.location,
    isp: record.isp || '',
    status: record.status,
    remark: record.remark || '',
  });
  modal.open = true;
}

// 保存 IP 段：先校验表单，再按创建/编辑模式调用对应接口，成功后关闭弹窗并刷新当前页列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  // 规整提交数据：字符串统一 trim，运营商与备注为空时传 undefined 表示未填写
  const payload = {
    cidr: form.cidr.trim(),
    location: form.location.trim(),
    isp: form.isp.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createIpLocation(payload);
      message.success('新增成功');
    } else {
      await updateIpLocation(modal.editingId, payload);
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

// 删除 IP 段：二次确认后调用删除接口并刷新列表；失败时向确认框抛出错误以保持弹窗并交由拦截器提示
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除 IP 段「${record.cidr}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteIpLocation(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 页面挂载后加载第一页 IP 网段数据
onMounted(loadData);
</script>

<style scoped>
.lookup-row {
  display: flex;
  gap: 8px;
  align-items: center;
}
.lookup-result {
  margin-top: 12px;
}
</style>
