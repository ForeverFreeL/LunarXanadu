<!-- 页面职责说明
  在线表单运行时组件（components/OnlineFormWidget.vue）
  业务定位：供菜单关联的在线表单页面与按钮弹窗复用，按表单 ID 加载在线表单定义并使用 FormCreate 渲染填写界面。
  核心能力：支持设计器规则（designerJson）与旧表单 Schema 自动转换；提交前执行表单校验与必填检查，成功后重置表单并抛出 submitted 事件。
-->
<template>
  <div class="online-form-widget" data-testid="online-form-widget">
    <a-spin :spinning="loading">
      <template v-if="formDef">
        <div v-if="showTitle" class="online-form-head">
          <div class="online-form-title" data-testid="online-form-title">{{ formDef.name }}</div>
          <div v-if="formDef.description" class="online-form-desc">{{ formDef.description }}</div>
        </div>
        <a-alert
          v-if="formDef.status !== 1"
          type="warning"
          show-icon
          message="该在线表单已停用，暂不可填写提交"
          style="margin-bottom: 12px"
        />
        <template v-else>
          <form-create
            v-if="rule.length"
            :key="renderKey"
            v-model="model"
            v-model:api="api"
            :rule="rule"
            :option="option"
          />
          <a-empty v-else description="该表单暂无可填写内容" />
          <div class="online-form-actions">
            <a-space>
              <a-button @click="handleReset">重置</a-button>
              <a-button
                type="primary"
                :loading="saving"
                :disabled="!rule.length"
                data-testid="online-form-submit"
                @click="handleSubmit"
              >
                提交
              </a-button>
            </a-space>
          </div>
        </template>
      </template>
      <a-empty v-else-if="!loading" :description="errorText || '未找到在线表单'" />
      <div v-else class="online-form-placeholder" />
    </a-spin>
  </div>
</template>

<script setup>
import { onMounted, ref, watch } from 'vue';
import { message } from 'ant-design-vue';
import formCreatePlugin from '@form-create/ant-design-vue';
import { getRuntimeForm, submitRuntimeFormData } from '../api/forms';
import { buildFillOption, resolveDesignerConfig } from '../utils/formDesigner';

// 本地按需注册 FormCreate 表单渲染组件，避免进入全局主包
const FormCreate = formCreatePlugin.$form();

const props = defineProps({
  formId: { type: [Number, String], required: true },
  showTitle: { type: Boolean, default: true },
});
const emit = defineEmits(['submitted']);

// 加载与提交状态
const loading = ref(false);
const saving = ref(false);
const errorText = ref('');
// 当前表单定义与渲染配置
const formDef = ref(null);
const rule = ref([]);
const option = ref({});
const model = ref({});
const api = ref({});
// 表单重新渲染 key：提交成功或重置时递增，强制 FormCreate 清空全部输入状态
const renderKey = ref(0);

// 按表单定义加载并以 FormCreate 配置初始化填写表单
function applyForm(form) {
  formDef.value = form;
  const config = resolveDesignerConfig(form);
  rule.value = config.rule;
  option.value = buildFillOption(config.option);
  model.value = {};
  api.value = {};
  renderKey.value += 1;
}

// 按表单 ID 加载运行时表单详情；支持父组件切换表单 ID 时自动重新加载
async function loadForm() {
  if (!props.formId) {
    formDef.value = null;
    rule.value = [];
    return;
  }
  loading.value = true;
  errorText.value = '';
  try {
    const data = await getRuntimeForm(props.formId);
    if (!data) throw new Error('empty');
    applyForm(data);
  } catch {
    formDef.value = null;
    rule.value = [];
    errorText.value = '加载在线表单失败或无权访问';
  } finally {
    loading.value = false;
  }
}

// 重置表单：清空全部填写内容并重新渲染
function handleReset() {
  model.value = {};
  api.value = {};
  renderKey.value += 1;
}

// 提交表单：先执行 FormCreate 校验，通过后调用运行时提交接口，成功后重置并抛出 submitted 事件
async function handleSubmit() {
  const formApi = api.value;
  if (!formDef.value) return;
  if (!formApi || typeof formApi.validate !== 'function') {
    message.warning('表单尚未渲染完成，请稍后重试');
    return;
  }
  try {
    await formApi.validate();
  } catch {
    message.warning('请检查表单必填项与校验规则');
    return;
  }
  const data = typeof formApi.formData === 'function' ? formApi.formData() : { ...model.value };
  saving.value = true;
  try {
    await submitRuntimeFormData(formDef.value.id, data);
    message.success('提交成功');
    handleReset();
    emit('submitted');
  } catch {
    // 错误提示由请求拦截器统一处理
  } finally {
    saving.value = false;
  }
}

watch(() => props.formId, () => loadForm());
onMounted(loadForm);
</script>

<style scoped>
.online-form-head {
  margin-bottom: 14px;
  padding-bottom: 10px;
  border-bottom: 1px solid #f0f0f0;
}
.online-form-title {
  font-size: 18px;
  font-weight: 600;
  color: #262626;
}
.online-form-desc {
  margin-top: 4px;
  color: #8c8c8c;
  font-size: 13px;
}
.online-form-actions {
  margin-top: 16px;
  padding-top: 12px;
  border-top: 1px solid #f0f0f0;
  display: flex;
  justify-content: flex-end;
}
.online-form-placeholder {
  min-height: 120px;
}
</style>
