<template>
  <div class="codegen-page">
    <a-card class="page-card" :bordered="false" :title="t('codegen.title')">
      <template #extra>
        <a-button :loading="loading" @click="reloadAll">
          <template #icon><ReloadOutlined /></template>
          {{ t('codegen.refresh') }}
        </a-button>
      </template>

      <a-row :gutter="16">
        <a-col :xs="24" :lg="8">
          <div class="panel-title">{{ t('codegen.tables') }} ({{ filteredTables.length }})</div>
          <a-input
            v-model:value="tableFilter"
            :placeholder="t('codegen.tableSearch')"
            allow-clear
            style="margin-bottom: 12px"
          />
          <a-table
            row-key="tableName"
            size="small"
            data-testid="codegen-table-list"
            :columns="tableColumns"
            :data-source="filteredTables"
            :pagination="{ pageSize: 8, size: 'small' }"
            :custom-row="customTableRow"
            :row-class-name="rowClassName"
          />
        </a-col>

        <a-col :xs="24" :lg="16">
          <div class="panel-title">{{ t('codegen.config') }}</div>
          <a-form layout="vertical" :model="form">
            <a-row :gutter="16">
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.tableName')">
                  <a-input v-model:value="form.tableName" readonly data-testid="codegen-table-name" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.entityName')">
                  <a-input v-model:value="form.entityName" placeholder="SysDemo" data-testid="codegen-entity" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.moduleName')">
                  <a-input v-model:value="form.moduleName" placeholder="system" data-testid="codegen-module" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.menuName')">
                  <a-input v-model:value="form.menuName" placeholder="演示管理" data-testid="codegen-menu-name" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.parentMenu')">
                  <a-tree-select
                    v-model:value="form.parentMenuId"
                    :tree-data="menuTreeSelect"
                    allow-clear
                    tree-default-expand-all
                    :dropdown-style="{ maxHeight: '300px', overflow: 'auto' }"
                    style="width: 100%"
                  />
                </a-form-item>
              </a-col>
            </a-row>

            <div class="panel-subtitle">{{ t('codegen.columns') }} ({{ columns.length }})</div>
            <a-table
              row-key="columnName"
              size="small"
              :columns="columnColumns"
              :data-source="columns"
              :pagination="{ pageSize: 5, size: 'small' }"
            />

            <div class="generate-actions">
              <a-button
                type="primary"
                :disabled="!form.tableName || !canGenerate"
                :loading="generating"
                data-testid="codegen-generate"
                @click="handleGenerate"
              >
                {{ t('codegen.generate') }}
              </a-button>
              <span class="hint">{{ t('codegen.hint') }}</span>
            </div>
          </a-form>
        </a-col>
      </a-row>
    </a-card>

    <a-card
      v-if="result"
      class="page-card"
      :bordered="false"
      :title="t('codegen.result')"
      data-testid="codegen-result"
    >
      <a-alert
        type="success"
        show-icon
        :message="t('codegen.resultMessage', '', { entity: result.entityName, count: result.files.length })"
        style="margin-bottom: 12px"
      />
      <a-tabs v-model:active-key="activeFileKey">
        <a-tab-pane v-for="file in result.files" :key="file.path" :tab="file.path">
          <div class="file-actions">
            <a-tag>{{ file.language }}</a-tag>
            <a-button size="small" @click="copyText(file.content)">{{ t('codegen.copy') }}</a-button>
          </div>
          <pre class="code-block">{{ file.content }}</pre>
        </a-tab-pane>
      </a-tabs>

      <div class="panel-subtitle">{{ t('codegen.menuSql') }}</div>
      <div class="file-actions">
        <a-button size="small" @click="copyText(result.menuSql)">{{ t('codegen.copy') }}</a-button>
      </div>
      <pre class="code-block" data-testid="codegen-menu-sql">{{ result.menuSql }}</pre>
    </a-card>

    <a-card class="page-card" :bordered="false" :title="t('codegen.history')">
      <a-table
        row-key="id"
        size="small"
        :columns="historyColumns"
        :data-source="history"
        :pagination="{ pageSize: 5, size: 'small' }"
      />
    </a-card>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined } from '@ant-design/icons-vue';
import {
  generateCode,
  getCodeGenColumns,
  getCodeGenHistory,
  getCodeGenTables,
  getMenuTree,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const localeStore = useLocaleStore();
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const canGenerate = computed(() => userStore.hasPermission('system:codegen:generate'));

const loading = ref(false);
const generating = ref(false);
const tables = ref([]);
const columns = ref([]);
const history = ref([]);
const menus = ref([]);
const result = ref(null);
const activeFileKey = ref('');
const tableFilter = ref('');

const form = reactive({
  tableName: '',
  entityName: '',
  moduleName: 'system',
  menuName: '',
  parentMenuId: undefined,
});

const filteredTables = computed(() => {
  const keyword = tableFilter.value.trim().toLowerCase();
  if (!keyword) {
    return tables.value;
  }
  return tables.value.filter((item) => item.tableName.toLowerCase().includes(keyword));
});

const tableColumns = computed(() => [
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName' },
  { title: t('codegen.columnCount'), dataIndex: 'columnCount', key: 'columnCount', width: 64 },
]);

const columnColumns = computed(() => [
  { title: t('codegen.columnName'), dataIndex: 'columnName', key: 'columnName' },
  { title: t('codegen.dataType'), dataIndex: 'dataType', key: 'dataType', width: 110 },
  { title: t('codegen.nullable'), dataIndex: 'isNullable', key: 'isNullable', width: 70 },
  { title: t('codegen.primaryKey'), dataIndex: 'isPrimaryKey', key: 'isPrimaryKey', width: 70 },
]);

const historyColumns = computed(() => [
  { title: t('codegen.entityName'), dataIndex: 'entityName', key: 'entityName' },
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName' },
  { title: t('codegen.moduleName'), dataIndex: 'moduleName', key: 'moduleName' },
  { title: t('codegen.result'), dataIndex: 'fileCount', key: 'fileCount', width: 80 },
  { title: t('codegen.historyTime'), dataIndex: 'createTime', key: 'createTime', width: 170 },
]);

function buildMenuOptions(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: localeStore.t(`menu.${node.path}`, node.name),
      value: node.id,
      children: node.children?.length ? buildMenuOptions(node.children) : undefined,
    }));
}

const menuTreeSelect = computed(() => buildMenuOptions(menus.value));

function findMenuIdByName(nodes, name) {
  for (const node of nodes || []) {
    if (node.name === name) {
      return node.id;
    }
    const matched = findMenuIdByName(node.children, name);
    if (matched) {
      return matched;
    }
  }
  return undefined;
}

function customTableRow(record) {
  return {
    onClick: () => selectTable(record),
  };
}

function rowClassName(record) {
  return record.tableName === form.tableName ? 'selected-row' : '';
}

async function selectTable(record) {
  form.tableName = record.tableName;
  form.entityName = record.entityNameSuggestion || '';
  try {
    columns.value = (await getCodeGenColumns(record.tableName)) || [];
  } catch {
    columns.value = [];
  }
}

async function reloadAll() {
  loading.value = true;
  try {
    const [tableData, historyData, menuData] = await Promise.all([
      getCodeGenTables(),
      getCodeGenHistory(),
      getMenuTree(),
    ]);
    tables.value = tableData || [];
    history.value = historyData || [];
    menus.value = menuData || [];
    if (form.parentMenuId === undefined) {
      form.parentMenuId = findMenuIdByName(menus.value, '系统管理');
    }
    if (!form.tableName && tables.value.length > 0) {
      const preferred = tables.value.find((item) => item.tableName === 'sys_config') || tables.value[0];
      await selectTable(preferred);
    }
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

async function handleGenerate() {
  if (!form.tableName) {
    message.warning(t('codegen.selectTableFirst'));
    return;
  }
  if (!form.entityName.trim() || !form.moduleName.trim() || !form.menuName.trim()) {
    message.warning(t('codegen.fillRequired'));
    return;
  }

  generating.value = true;
  try {
    const data = await generateCode({
      tableName: form.tableName,
      entityName: form.entityName.trim(),
      moduleName: form.moduleName.trim(),
      menuName: form.menuName.trim(),
      parentMenuId: form.parentMenuId ?? null,
    });
    result.value = data;
    activeFileKey.value = data.files?.[0]?.path || '';
    message.success(t('codegen.generateSuccess'));
    history.value = (await getCodeGenHistory()) || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    generating.value = false;
  }
}

async function copyText(text) {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
    } else {
      const area = document.createElement('textarea');
      area.value = text;
      area.style.position = 'fixed';
      area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();
      document.execCommand('copy');
      area.remove();
    }
    message.success(t('codegen.copied'));
  } catch {
    message.warning(t('codegen.copied'));
  }
}

onMounted(reloadAll);
</script>

<style scoped>
.panel-title {
  font-size: 15px;
  font-weight: 600;
  margin-bottom: 12px;
}
.panel-subtitle {
  font-size: 14px;
  font-weight: 600;
  margin: 14px 0 10px;
}
.generate-actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 16px;
}
.hint {
  color: var(--lx-text-secondary);
  font-size: 12px;
  line-height: 1.5;
}
.file-actions {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 8px;
}
.code-block {
  margin: 0;
  padding: 12px;
  border-radius: 8px;
  background: #0f172a;
  color: #e2e8f0;
  font-size: 12px;
  line-height: 1.55;
  overflow: auto;
  max-height: 380px;
  white-space: pre;
}
:deep(.selected-row td) {
  background: rgba(22, 119, 255, 0.12) !important;
}
</style>
