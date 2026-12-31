<!-- 运行配置中心面板：动态渲染各配置节表单并支持保存热更新与恢复默认值。 -->
<!--  组件说明：运行配置中心面板（RuntimeConfigPanel.vue）
  模块职责：按后端返回的配置节与字段元数据动态渲染运行期配置表单，支持保存热更新、恢复部署默认值与敏感项脱敏显示。
  数据流：GET /api/system/runtime-config/schema -> 配置节/字段模型 -> 用户编辑 -> PUT /api/system/runtime-config/{section}
          保存后后端热更新配置单例并加密落库；POST .../reset 删除覆盖并恢复 appsettings/环境变量默认值。
-->
<template>
  <a-card class="page-card" :bordered="false" title="运行配置中心" data-testid="runtime-config-panel">
    <template #extra>
      <a-button size="small" :loading="loading" @click="loadSchema">刷新配置</a-button>
    </template>
    <a-alert
      type="info"
      show-icon
      message="以下运行期配置保存后立即应用到当前服务实例（多实例部署需同步重启其他实例）；数据库、缓存、JWT、CORS 等启动级配置仍请在部署环境文件中修改。"
      style="margin-bottom: 12px"
    />
    <a-spin :spinning="loading">
      <a-collapse v-model:activeKey="activeKeys">
        <a-collapse-panel v-for="section in sections" :key="section.key" :header="`${section.title}（${section.key}）`">
          <div class="section-desc">{{ section.description }}</div>
          <a-form layout="vertical">
            <a-row :gutter="[16, 0]">
              <a-col v-for="field in section.fields" :key="field.key" :xs="24" :md="12" :lg="8">
                <a-form-item :label="field.label">
                  <a-switch v-if="field.type === 'bool'" v-model:checked="models[section.key][field.key]" />
                  <a-input-number
                    v-else-if="field.type === 'int'"
                    v-model:value="models[section.key][field.key]"
                    :min="0"
                    style="width: 100%"
                    :placeholder="field.placeholder || '请输入整数'"
                  />
                  <a-select
                    v-else-if="field.type === 'select'"
                    v-model:value="models[section.key][field.key]"
                    :options="(field.options || []).map((x) => ({ value: x, label: x }))"
                  />
                  <a-input-password
                    v-else-if="field.type === 'secret'"
                    v-model:value="models[section.key][field.key]"
                    :placeholder="field.placeholder || (field.configured ? '已配置，留空保持不变' : '未配置')"
                    autocomplete="new-password"
                  />
                  <a-textarea
                    v-else-if="field.type === 'textarea'"
                    v-model:value="models[section.key][field.key]"
                    :rows="3"
                    :placeholder="field.placeholder || ''"
                  />
                  <a-input v-else v-model:value="models[section.key][field.key]" :placeholder="field.placeholder || ''" />
                  <div v-if="field.help" class="field-help">{{ field.help }}</div>
                </a-form-item>
              </a-col>
            </a-row>
          </a-form>
          <div class="section-actions">
            <a-button type="primary" :disabled="!canUpdate" :loading="savingKey === section.key" @click="handleSave(section)">
              保存配置
            </a-button>
            <a-button danger :disabled="!canUpdate" :loading="resettingKey === section.key" @click="handleReset(section)">
              恢复部署默认值
            </a-button>
          </div>
        </a-collapse-panel>
      </a-collapse>
    </a-spin>
  </a-card>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { getRuntimeConfigSchema, resetRuntimeConfig, saveRuntimeConfig } from '../api/system';
import { useUserStore } from '../stores/user';

const userStore = useUserStore();
// 是否具备配置修改权限：无权限仅可查看脱敏后的配置值
const canUpdate = () => userStore.hasPermission('system:config:update');
// 配置节列表与加载状态
const loading = ref(false);
const sections = ref([]);
// 每个配置节的表单模型：sectionKey -> { fieldKey: value }，布尔为 boolean、整数为 number、其余为字符串
const models = reactive({});
// 默认展开前两个配置节，避免一次渲染全部配置表单过长
const activeKeys = ref(['Email', 'Sms']);
const savingKey = ref('');
const resettingKey = ref('');

// 将后端返回字段值转换为表单控件所需类型
function convertFieldValue(field, raw) {
  if (field.type === 'bool') return raw === 'true';
  if (field.type === 'int') return raw === '' || raw === null || raw === undefined ? null : Number(raw);
  return raw || '';
}

// 加载配置节与字段元数据，重建表单模型
async function loadSchema() {
  loading.value = true;
  try {
    const list = (await getRuntimeConfigSchema()) || [];
    sections.value = list;
    for (const section of list) {
      const sectionModel = {};
      for (const field of section.fields) {
        sectionModel[field.key] = convertFieldValue(field, field.value);
      }
      models[section.key] = sectionModel;
    }
    if (activeKeys.value.length === 0 && list.length) {
      activeKeys.value = list.slice(0, 2).map((x) => x.key);
    }
  } catch {
    sections.value = [];
  } finally {
    loading.value = false;
  }
}

// 保存单个配置节：布尔/数字转为字符串提交；敏感项留空由后端保持原值
async function handleSave(section) {
  const model = models[section.key] || {};
  const values = {};
  for (const field of section.fields) {
    const v = model[field.key];
    if (field.type === 'secret' && !v) continue;
    values[field.key] = field.type === 'bool' ? (v ? 'true' : 'false') : String(v ?? '');
  }
  savingKey.value = section.key;
  try {
    await saveRuntimeConfig(section.key, { values });
    message.success(`${section.title} 配置已保存并生效`);
    await loadSchema();
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    savingKey.value = '';
  }
}

// 恢复部署默认值：二次确认后删除覆盖并重新读取配置
function handleReset(section) {
  Modal.confirm({
    title: `确认恢复「${section.title}」的部署默认值？`,
    content: '将删除该配置节在运行配置中心的覆盖记录，恢复为 appsettings.json / 环境变量中的值。',
    okText: '恢复默认',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      resettingKey.value = section.key;
      try {
        await resetRuntimeConfig(section.key);
        message.success('已恢复部署默认值');
        await loadSchema();
      } finally {
        resettingKey.value = '';
      }
    },
  });
}

onMounted(loadSchema);
</script>

<style scoped>
.section-desc {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-bottom: 12px;
}
.field-help {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-top: 4px;
}
.section-actions {
  display: flex;
  gap: 12px;
  margin-top: 4px;
}
</style>
