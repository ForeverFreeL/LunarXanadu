<!--
  页面说明：系统参数配置页（system/config）。
  对应后端：ConfigsController（前端接口封装在 src/api/system 的 getConfigs/createConfig/updateConfig/deleteConfig）。
  核心流程：顶部“租户品牌配置”卡片为每个租户维护唯一一条品牌记录（Logo 图片/文字标记、品牌名称、副标题与水印）；
  下方为通用系统参数列表，按配置名称/配置键关键字与分组筛选，分页展示配置值、分组、来源（内置/自定义）和备注；
  支持新增自定义配置、编辑已有配置、删除配置；内置配置（isBuiltIn）禁止删除，仅保留编辑能力。
-->
<template>
  <div>
    <!-- 运行配置中心：可视化维护邮件/短信/支付/OAuth/LDAP/MQTT/存储/安全策略等运行期配置 -->
    <runtime-config-panel />
    <!-- 租户品牌配置卡片：每个租户唯一一条记录，统一配置 Logo 图片/文字标记、品牌名称、副标题与水印，替代原先分散的多条品牌配置 -->
    <a-card class="page-card branding-card" :bordered="false" title="租户品牌配置">
      <template #extra>
        <a-tag color="blue">{{ userStore.userInfo?.tenantName || '当前租户' }}</a-tag>
      </template>
      <a-spin :spinning="branding.loading">
        <a-form ref="brandingFormRef" :model="branding.form" :rules="brandingRules" layout="vertical">
          <a-row :gutter="[16, 0]">
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="品牌名称" name="brandName">
                <a-input
                  v-model:value="branding.form.brandName"
                  :maxlength="128"
                  placeholder="登录页与左上角显示名称"
                  data-testid="branding-name"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="品牌副标题" name="brandSubtitle">
                <a-input
                  v-model:value="branding.form.brandSubtitle"
                  :maxlength="256"
                  placeholder="留空使用默认副标题"
                  data-testid="branding-subtitle"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Logo 文字标记" name="logoMark">
                <a-input
                  v-model:value="branding.form.logoMark"
                  :maxlength="8"
                  placeholder="未上传图片时显示，如 L"
                  data-testid="branding-mark"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="水印文本" name="watermarkText">
                <a-input
                  v-model:value="branding.form.watermarkText"
                  :maxlength="128"
                  placeholder="留空使用品牌名称"
                  data-testid="branding-watermark-text"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="24" :md="16" :lg="12">
              <a-form-item label="Logo 图片地址 / 上传图片" name="logoUrl">
                <a-input
                  v-model:value="branding.form.logoUrl"
                  :maxlength="800000"
                  placeholder="支持图片 Base64、http(s) 链接或 / 开头的站内路径"
                  data-testid="branding-logo-url"
                />
                <!-- 上传按钮与提示不参与 logoUrl 表单值收集，避免 Form.Item 同时收集输入框与上传组件触发控制台警告 -->
                <a-form-item-rest>
                  <div class="branding-logo-actions">
                    <a-upload
                      accept="image/png,image/jpeg,image/gif,image/webp,image/svg+xml"
                      :show-upload-list="false"
                      :before-upload="handleLogoUpload"
                    >
                      <a-button size="small" data-testid="branding-logo-upload">上传 Logo 图片</a-button>
                    </a-upload>
                    <a-button v-if="branding.form.logoUrl" size="small" @click="branding.form.logoUrl = ''">清除图片</a-button>
                    <span class="branding-tip">建议 512KB 以内，图片以 Base64 保存</span>
                  </div>
                </a-form-item-rest>
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="页面与文件水印">
                <a-switch
                  v-model:checked="branding.form.watermarkEnabled"
                  checked-children="开启"
                  un-checked-children="关闭"
                  data-testid="branding-watermark-switch"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="24" :md="16" :lg="18">
              <a-form-item label="效果预览">
                <div class="branding-preview" data-testid="branding-preview">
                  <div class="branding-preview-logo">
                    <img v-if="branding.form.logoUrl" :src="branding.form.logoUrl" alt="Logo 预览" />
                    <span v-else>{{ (branding.form.logoMark || branding.form.brandName || 'L').slice(0, 1).toUpperCase() }}</span>
                  </div>
                  <div class="branding-preview-text">
                    <div class="branding-preview-name">{{ branding.form.brandName || 'LunarXanadu' }}</div>
                    <div class="branding-preview-subtitle">{{ branding.form.brandSubtitle || '默认副标题（按当前语言显示）' }}</div>
                  </div>
                </div>
              </a-form-item>
            </a-col>
          </a-row>
          <div class="branding-actions">
            <a-button
              type="primary"
              :loading="branding.saving"
              :disabled="!can('system:config:update')"
              data-testid="branding-save"
              @click="handleSaveBranding"
            >
              保存品牌配置
            </a-button>
            <a-button :disabled="branding.loading" @click="loadBranding">{{ t('common.reset') }}</a-button>
          </div>
        </a-form>
      </a-spin>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按配置名称/配置键和分组筛选；新增按钮位于表格工具栏左侧并受 system:config:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="配置名称 / 配置键"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.groupName"
            placeholder="分组"
            allow-clear
            style="width: 140px"
            @press-enter="handleSearch"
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

      <!-- 配置列表表格：展示配置名称/键/值/分组/来源/备注/创建时间，操作列按权限显示编辑与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:config:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增配置
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <!-- 来源列：区分系统初始化内置配置（蓝色标签）与用户自定义配置 -->
          <template v-if="column.key === 'isBuiltIn'">
            <a-tag :color="record.isBuiltIn ? 'blue' : 'default'">{{ record.isBuiltIn ? '内置' : '自定义' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <!-- 操作列：内置配置的删除按钮禁用，避免误删系统运行依赖的默认参数 -->
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:config:update')" type="link" size="small" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button
                v-if="can('system:config:delete')"
                type="link"
                size="small"
                danger
                :disabled="record.isBuiltIn"
                @click="handleDelete(record)"
              >
                {{ t('common.delete') }}
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑配置弹窗：宽度加宽至 1160px 并使用响应式栅格（宽屏 4 列/中屏 3 列），通过 formRef 做字段必填与配置键格式校验 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增配置' : '编辑配置'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="配置名称" name="name">
              <a-input v-model:value="form.name" placeholder="请输入配置名称" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="配置键" name="configKey">
              <a-input v-model:value="form.configKey" placeholder="例如 system.name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="分组" name="groupName">
              <a-input v-model:value="form.groupName" placeholder="例如 system" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="配置值" name="configValue">
              <a-textarea v-model:value="form.configValue" :rows="3" :maxlength="2048" placeholder="请输入配置值" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createConfig,
  deleteConfig,
  getBranding,
  getConfigs,
  updateBranding,
  updateConfig,
} from '../../../api/system';
import RuntimeConfigPanel from '../../../components/RuntimeConfigPanel.vue';
import { useUserStore } from '../../../stores/user';
import { useBrandingStore } from '../../../stores/branding';
import { formatTime } from '../../../utils/format';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();
// 全局品牌仓库：保存当前租户品牌后同步更新，登录页/后台布局的 Logo 与品牌文字无需刷新即可生效。
const brandingStore = useBrandingStore();
// 权限判断工具：按权限码校验当前用户是否可操作配置（新增/编辑/删除分别对应 system:config:create/update/delete）
const can = (code) => userStore.hasPermission(code);

// 参数列表加载中标志
const loading = ref(false);
// 当前页配置列表数据（来自 getConfigs 返回的 items）
const rows = ref([]);
// 列表筛选条件：keyword 匹配配置名称或配置键，groupName 按分组精确过滤
const query = reactive({ keyword: '', groupName: '' });
// 配置列表分页参数：current 页码、pageSize 每页条数、total 后端总记录数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 配置列表表头定义：配置值列省略展示，来源列展示 isBuiltIn 转换后的“内置/自定义”
const columns = [
  { title: '配置名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '配置键', dataIndex: 'configKey', key: 'configKey', width: 210 },
  { title: '配置值', dataIndex: 'configValue', key: 'configValue', ellipsis: true },
  { title: '分组', dataIndex: 'groupName', key: 'groupName', width: 110 },
  { title: '来源', dataIndex: 'isBuiltIn', key: 'isBuiltIn', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', width: 180, ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 140, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 显隐、saving 提交 loading、mode 区分新增/编辑、editingId 当前编辑配置 id
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 新增/编辑表单实例引用，用于 handleSave 中调用 validate() 执行 antd 表单校验
const formRef = ref();
// 生成一份空白配置表单：新配置默认归入 default 分组
const emptyForm = () => ({ name: '', configKey: '', configValue: '', groupName: 'default', remark: '' });
// 新增/编辑表单数据：name 配置名称、configKey 配置键、configValue 配置值、groupName 分组、remark 备注
const form = reactive(emptyForm());
// 表单校验规则：名称/配置键/分组必填，配置键限制 2-128 位字母、数字、下划线、点或短横线
const rules = {
  name: [{ required: true, message: '请输入配置名称' }],
  configKey: [
    { required: true, message: '请输入配置键' },
    { pattern: /^[a-zA-Z0-9_.-]{2,128}$/, message: '2-128 位字母、数字、下划线、点或短横线' },
  ],
  groupName: [{ required: true, message: '请输入分组' }],
};

// 分页查询参数配置：携带当前页、每页条数及关键字/分组条件，回填列表与总数
async function loadData() {
  loading.value = true;
  try {
    const data = await getConfigs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      groupName: query.groupName || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格分页变更回调：更新分页状态后重新请求配置列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或输入框回车：重置到第一页并按当前筛选条件查询
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置筛选：清空关键字与分组、回到第一页并重新加载
function handleReset() {
  query.keyword = '';
  query.groupName = '';
  pagination.current = 1;
  loadData();
}

// 打开新增配置弹窗：清空表单并使用默认分组 default
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 打开编辑配置弹窗：将当前行字段回填表单，备注与值做空值兜底
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name,
    configKey: record.configKey,
    configValue: record.configValue || '',
    groupName: record.groupName || 'default',
    remark: record.remark || '',
  });
  modal.open = true;
}

// 保存配置：先执行表单校验，通过后整理 payload（去除首尾空白、空备注转为 null）并按模式提交
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  const payload = {
    name: form.name.trim(),
    configKey: form.configKey.trim(),
    configValue: form.configValue ?? '',
    groupName: form.groupName.trim(),
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createConfig(payload);
      message.success('新增成功');
    } else {
      await updateConfig(modal.editingId, payload);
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

// 删除配置：二次确认后调用删除接口并刷新列表；失败时抛出异常让确认框保持打开
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除配置「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteConfig(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// ===== 租户品牌配置：每个租户唯一一条记录，保存 Logo、品牌名称/副标题与水印设置 =====
// 品牌表单状态：loading 加载中、saving 保存中、form 为当前租户品牌表单数据
const branding = reactive({
  loading: false,
  saving: false,
  form: {
    brandName: 'LunarXanadu',
    brandSubtitle: '',
    logoUrl: '',
    logoMark: 'L',
    watermarkEnabled: false,
    watermarkText: 'LunarXanadu',
  },
});
// 品牌表单实例引用，保存前执行必填校验
const brandingFormRef = ref();
// 品牌表单校验规则：品牌名称必填
const brandingRules = {
  brandName: [{ required: true, message: '请输入品牌名称', trigger: 'blur' }],
};

// 加载当前租户品牌配置并回填品牌表单：接口异常时保留表单默认值，错误提示由拦截器处理。
async function loadBranding() {
  branding.loading = true;
  try {
    const data = await getBranding();
    Object.assign(branding.form, {
      brandName: data?.brandName || 'LunarXanadu',
      brandSubtitle: data?.brandSubtitle || '',
      logoUrl: data?.logoUrl || '',
      logoMark: data?.logoMark || 'L',
      watermarkEnabled: !!data?.watermarkEnabled,
      watermarkText: data?.watermarkText || '',
    });
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    branding.loading = false;
  }
}

// 处理 Logo 图片选择：校验图片类型与 512KB 大小上限后读取为 Data URL 并回填 logoUrl 输入框，阻止默认上传行为。
function handleLogoUpload(file) {
  if (!/^image\/(png|jpeg|jpg|gif|webp|svg\+xml)$/i.test(file?.type || '')) {
    message.warning('Logo 仅支持 PNG/JPG/GIF/WEBP/SVG 图片');
    return false;
  }
  if (file.size > 512 * 1024) {
    message.warning('Logo 图片不能超过 512KB');
    return false;
  }
  const reader = new FileReader();
  reader.onload = () => {
    branding.form.logoUrl = String(reader.result || '');
  };
  reader.readAsDataURL(file);
  return false;
}

// 保存当前租户品牌配置：校验必填后调用品牌保存接口，成功时同步更新全局品牌仓库与用户资料中的水印展示字段。
async function handleSaveBranding() {
  try {
    await brandingFormRef.value.validate();
  } catch {
    return;
  }
  branding.saving = true;
  try {
    const saved = await updateBranding({
      brandName: branding.form.brandName.trim(),
      brandSubtitle: (branding.form.brandSubtitle || '').trim(),
      logoUrl: (branding.form.logoUrl || '').trim() || null,
      logoMark: (branding.form.logoMark || '').trim(),
      watermarkEnabled: !!branding.form.watermarkEnabled,
      watermarkText: (branding.form.watermarkText || '').trim(),
    });
    brandingStore.apply(saved);
    if (userStore.userInfo) {
      userStore.userInfo.watermarkEnabled = !!saved?.watermarkEnabled;
      userStore.userInfo.watermarkText = saved?.watermarkText || saved?.brandName || 'LunarXanadu';
    }
    message.success('保存成功');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    branding.saving = false;
  }
}

// 页面首次挂载时并行加载品牌配置与第一页系统配置列表
onMounted(() => {
  loadBranding();
  loadData();
});
</script>

<style scoped>
/* 品牌配置卡片与下方系统配置列表之间保留 16px 间距，符合页面卡片间距规范 */
.branding-card {
  margin-bottom: 16px;
}
/* Logo 地址输入框下方操作区：上传/清除按钮与提示文字横向排列并在窄屏自动换行 */
.branding-logo-actions {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 8px;
}
/* 辅助提示文字使用次级文字色与 12px 字号，避免与可操作控件抢视线 */
.branding-tip {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
}
/* 品牌效果预览：模拟登录页/侧栏品牌区的方形容器与品牌名称、副标题排版 */
.branding-preview {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 52px;
  padding: 8px 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
.branding-preview-logo {
  width: 40px;
  height: 40px;
  border-radius: 10px;
  background: var(--lx-primary, #1677ff);
  color: #fff;
  font-size: 20px;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  flex-shrink: 0;
}
.branding-preview-logo img {
  width: 100%;
  height: 100%;
  object-fit: contain;
}
.branding-preview-name {
  font-size: 16px;
  font-weight: 600;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
.branding-preview-subtitle {
  margin-top: 2px;
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
/* 保存与重置按钮之间保留 12px 间距，主按钮在左、次要按钮在右 */
.branding-actions {
  display: flex;
  gap: 12px;
  padding-top: 4px;
}
</style>
