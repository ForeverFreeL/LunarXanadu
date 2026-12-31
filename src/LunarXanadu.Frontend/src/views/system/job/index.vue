<!--
  页面说明：系统管理 - 定时任务管理页（src/LunarXanadu.Frontend/src/views/system/job/index.vue）
  对应后端：Operations API 的 /system/jobs 系列接口（列表、处理器列表、Cron 预览、创建、更新、删除、立即执行、暂停、恢复、执行日志）
  核心流程：按名称/Cron/处理器关键字与状态分页查看任务；新增/编辑弹窗维护名称、Cron、处理器、参数与状态，
           并可调用后端预览 Cron 最近执行时间；支持立即执行、暂停/恢复、删除及分页查看任务执行日志（成功/失败与错误详情）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按任务名称/Cron/处理器关键字与任务状态筛选；新增任务按钮位于表格工具栏左侧并受 system:job:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="任务名称 / Cron / 处理器"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="任务状态"
            allow-clear
            style="width: 130px"
            :options="statusOptions"
          />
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

      <!-- 定时任务分页表格：展示名称、Cron、处理器（名称+说明）、状态、下次/上次执行、执行次数及操作列 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1350 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:job:create')" type="primary" data-testid="job-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            {{ t('job.create', '新增任务') }}
          </a-button>
          <a-button v-if="can('system:job:list')" data-testid="job-handler-manage" @click="openHandlerManager">
            <template #icon><SettingOutlined /></template>
            {{ t('job.handlerManage', '处理器管理') }}
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">
              {{ record.status === 1 ? '启用' : '暂停' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'cron'">
            {{ record.scheduleType === 'interval' ? `每 ${record.intervalSeconds} 秒` : record.cron }}
          </template>
          <template v-else-if="column.key === 'handler'">
            {{ handlerLabel(record.handler) }}
          </template>
          <template v-else-if="column.key === 'nextRunTime'">
            {{ formatTime(record.nextRunTime) }}
          </template>
          <template v-else-if="column.key === 'lastRunTime'">
            {{ formatTime(record.lastRunTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:job:update')" type="link" size="small" @click="openEdit(record)">
                编辑
              </a-button>
              <a-button v-if="can('system:job:run')" type="link" size="small" @click="handleRun(record)">
                立即执行
              </a-button>
              <a-button v-if="can('system:job:update') && record.status === 1" type="link" size="small" @click="handlePause(record)">
                暂停
              </a-button>
              <a-button v-if="can('system:job:update') && record.status !== 1" type="link" size="small" @click="handleResume(record)">
                恢复
              </a-button>
              <a-button type="link" size="small" @click="openLogs(record)">日志</a-button>
              <a-button v-if="can('system:job:delete')" type="link" size="small" danger @click="handleDelete(record)">
                删除
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑任务弹窗：宽度加宽至 1160px 并使用响应式栅格，维护任务名称、处理器、调度方式/Cron 表达式、状态、备注与任务参数 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增定时任务' : '编辑定时任务'"
      :confirm-loading="modal.saving"
      :width="1160"
      centered
      :body-style="{ maxHeight: 'calc(100vh - 240px)', overflowY: 'auto' }"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="任务名称" name="name">
              <a-input v-model:value="form.name" :maxlength="64" placeholder="例如 清理过期会话" data-testid="job-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="任务处理器" name="handler">
              <a-select
                v-model:value="form.handler"
                show-search
                option-filter-prop="label"
                :options="handlerOptions"
                data-testid="job-handler"
                @change="handleHandlerChange"
              />
              <!-- 展示当前处理器的分类与风险等级提示，高风险处理器需要高级任务权限 -->
              <div v-if="currentHandler" class="handler-meta">
                <a-tag color="blue">{{ currentHandler.category || '基础' }}</a-tag>
                <a-tag v-if="currentHandler.isCustom" color="purple">自定义</a-tag>
                <a-tag v-if="currentHandler.riskLevel === 'high'" color="red">高风险</a-tag>
                <a-tag v-else-if="currentHandler.riskLevel === 'medium'" color="orange">中风险</a-tag>
                <a-tag v-else color="default">低风险</a-tag>
                <span v-if="currentHandler.riskLevel === 'high'" class="handler-risk-tip">需要高级任务权限（system:job:advanced）</span>
              </div>
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item :label="t('job.scheduleType', '调度方式')" name="scheduleType">
              <a-radio-group
                v-model:value="form.scheduleType"
                :options="scheduleTypeOptions"
                option-type="button"
                data-testid="job-schedule-type"
                @change="handleScheduleTypeChange"
              />
            </a-form-item>
          </a-col>
          <a-col v-if="form.scheduleType === 'interval'" :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item :label="t('job.intervalLabel', '执行间隔（秒）')" name="intervalSeconds">
              <a-input-number
                v-model:value="form.intervalSeconds"
                :min="1"
                :max="86400"
                :precision="0"
                style="width: 100%"
                placeholder="例如 5"
                data-testid="job-interval-seconds"
              />
            </a-form-item>
          </a-col>
          <a-col v-if="form.scheduleType === 'cron'" :span="24">
            <a-form-item :label="t('job.cronLabel', 'Cron 表达式（分 时 日 月 周）')" name="cron">
              <div class="cron-row">
                <a-input
                  v-model:value="form.cron"
                  placeholder="例如 0 2 * * *"
                  data-testid="job-cron"
                />
                <a-button @click="handlePreviewCron">{{ t('job.preview', '预览') }}</a-button>
              </div>
              <div v-if="cronPreview.length" class="cron-preview">
                下次执行：{{ cronPreview.join('、') }}
              </div>
            </a-form-item>
          </a-col>
          <a-col v-else :span="24">
            <div class="cron-preview interval-tip">
              {{ t('job.intervalTip', '固定间隔模式：每隔指定秒数执行一次（1-86400 秒）；上一轮未结束时跳过本轮，不补跑错过的周期。') }}
            </div>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="256" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <!-- 配置化处理器按字段元数据动态渲染两列参数表单，未声明字段的旧处理器回退为原始文本输入框 -->
            <template v-if="hasHandlerFields">
              <div class="task-payload-header">
                <span class="task-payload-title">执行参数</span>
                <span class="task-payload-hint">根据所选处理器的字段定义自动生成，填写后直接映射到执行器</span>
              </div>
              <task-payload-fields
                ref="payloadFieldsRef"
                v-model="form.payload"
                :handler="currentHandler"
                :handlers="handlers"
                testid-prefix="job"
              />
            </template>
            <a-form-item v-else label="任务参数" name="payload">
              <a-textarea v-model:value="form.payload" :rows="3" :maxlength="8000" placeholder="传递给处理器的文本参数（选填）" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 任务处理器管理弹窗：查看、配置与删除管理员自定义的任务处理器模板 -->
    <a-modal
      v-model:open="handlerModal.open"
      title="任务处理器管理"
      :width="1160"
      centered
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <div class="handler-manager-header">
        <div class="handler-manager-tip">
          自定义处理器把内置/插件基础执行器（HTTP 请求、SQL、多步骤编排、插件动作、本地命令等）封装成带字段表单的任务类型，
          配置后可在新建任务时直接选择，无需修改代码；高风险基础执行器需要高级任务权限。
        </div>
        <a-button v-if="can('system:job:create')" type="primary" data-testid="custom-handler-create" @click="openCustomHandlerCreate">
          <template #icon><PlusOutlined /></template>
          新增处理器
        </a-button>
      </div>
      <app-data-table
        :columns="customHandlerColumns"
        :data-source="customHandlers"
        :loading="customHandlerLoading"
        :pagination="false"
        :show-toolbar="false"
        row-key="id"
        size="small"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            <div class="handler-name-cell">
              <span class="handler-display-name">{{ record.name }}</span>
              <span class="handler-code">{{ record.code }}</span>
            </div>
          </template>
          <template v-else-if="column.key === 'baseHandler'">
            {{ handlerLabel(record.baseHandler) }}
          </template>
          <template v-else-if="column.key === 'risk'">
            <a-tag :color="riskColor(record.riskLevel)">{{ riskLabel(record.riskLevel) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'fields'">
            {{ (record.fields || []).length }} 个字段
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">
              {{ record.status === 1 ? '启用' : '停用' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:job:update')" type="link" size="small" @click="openCustomHandlerEdit(record)">
                编辑
              </a-button>
              <a-button v-if="can('system:job:delete')" type="link" size="small" danger @click="handleCustomHandlerDelete(record)">
                删除
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-modal>

    <!-- 自定义任务处理器编辑弹窗：配置编码、基础执行器、参数字段定义与参数映射模板 -->
    <a-modal
      v-model:open="customModal.open"
      :title="customModal.mode === 'create' ? '新增自定义任务处理器' : '编辑自定义任务处理器'"
      :width="1160"
      centered
      :confirm-loading="customModal.saving"
      :body-style="{ maxHeight: 'calc(100vh - 240px)', overflowY: 'auto' }"
      destroy-on-close
      @ok="handleCustomHandlerSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="customFormRef" :model="customForm" :rules="customRules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="处理器编码" name="code">
              <a-input
                v-model:value="customForm.code"
                :disabled="customModal.mode === 'edit'"
                :maxlength="64"
                placeholder="小写字母开头，如 daily-cleanup"
                data-testid="custom-handler-code"
              />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="显示名称" name="name">
              <a-input
                v-model:value="customForm.name"
                :maxlength="64"
                placeholder="例如 每日清理过期数据"
                data-testid="custom-handler-name"
              />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="基础执行器" name="baseHandler">
              <a-select
                v-model:value="customForm.baseHandler"
                show-search
                option-filter-prop="label"
                :options="baseHandlerOptions"
                data-testid="custom-handler-base"
                @change="handleCustomBaseChange"
              />
            </a-form-item>
          </a-col>
          <a-col :span="6">
            <a-form-item label="分类" name="category">
              <a-input v-model:value="customForm.category" :maxlength="32" placeholder="自定义" />
            </a-form-item>
          </a-col>
          <a-col :span="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="customForm.status" :options="customStatusOptions" data-testid="custom-handler-status" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="用途说明" name="description">
              <a-input
                v-model:value="customForm.description"
                :maxlength="256"
                placeholder="展示在任务处理器下拉列表中的用途说明（选填）"
              />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="参数模板" name="payloadTemplate">
              <div class="handler-template-help">
                基础执行器最终收到的参数，直接填写下方各字段即可；需要引用任务参数字段时，可输入
                <code>{&#123;字段键&#125;}</code> 占位符（整值占位保留数字、布尔与对象/数组类型，字符串内嵌占位替换为字段文本）。
                全部留空时直接把任务参数原样传给基础执行器。
                <span v-if="customBaseMeta" class="handler-base-meta">
                  基础执行器风险：
                  <a-tag :color="riskColor(customBaseMeta.riskLevel)">{{ riskLabel(customBaseMeta.riskLevel) }}</a-tag>
                </span>
              </div>
              <!-- 参数模板按基础执行器的字段元数据渲染为结构化表单，替代原始 JSON 文本域；支持占位符写法 -->
              <task-payload-fields
                v-if="customBaseMeta && (customBaseMeta.fields || []).length"
                ref="customTemplateRef"
                v-model="customForm.payloadTemplate"
                :handler="customBaseMeta"
                :handlers="handlers"
                testid-prefix="custom-template"
                template-mode
              />
              <a-alert
                v-else
                type="info"
                show-icon
                message="当前基础执行器没有可配置的参数字段，留空即可；任务参数会原样传给基础执行器"
              />
              <div class="handler-template-tools">
                <a-button
                  v-if="customBaseMeta && (customBaseMeta.fields || []).length"
                  size="small"
                  type="link"
                  data-testid="custom-handler-fill-example"
                  @click="fillCustomTemplateExample"
                >
                  填入基础执行器参数示例
                </a-button>
                <span v-if="customForm.payloadTemplate" class="handler-template-preview" data-testid="custom-handler-template-preview">
                  当前模板：{{ customForm.payloadTemplate }}
                </span>
              </div>
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="任务参数字段">
              <div class="handler-field-list" data-testid="custom-handler-fields">
                <div v-for="(field, index) in customForm.fields" :key="index" class="handler-field-row">
                  <a-row :gutter="8">
                    <a-col :span="5">
                      <a-input
                        v-model:value="field.key"
                        placeholder="字段键，如 before"
                        :data-testid="`custom-handler-field-key-${index}`"
                      />
                    </a-col>
                    <a-col :span="5">
                      <a-input
                        v-model:value="field.label"
                        placeholder="显示名称"
                        :data-testid="`custom-handler-field-label-${index}`"
                      />
                    </a-col>
                    <a-col :span="4">
                      <a-select v-model:value="field.type" :options="fieldTypeOptions" />
                    </a-col>
                    <a-col :span="3">
                      <a-switch v-model:checked="field.required" checked-children="必填" un-checked-children="选填" />
                    </a-col>
                    <a-col :span="6">
                      <a-input v-model:value="field.placeholder" placeholder="占位提示（选填）" />
                    </a-col>
                    <a-col :span="1">
                      <a-button type="text" danger size="small" @click="removeCustomField(index)">
                        <template #icon><MinusCircleOutlined /></template>
                      </a-button>
                    </a-col>
                  </a-row>
                  <a-row v-if="field.type === 'select'" :gutter="8" class="handler-field-subrow">
                    <a-col :span="24">
                      <a-input v-model:value="field.optionsText" placeholder="下拉选项，用英文逗号分隔，例如 temp,longterm" />
                    </a-col>
                  </a-row>
                </div>
                <a-button
                  size="small"
                  :disabled="customForm.fields.length >= 20"
                  data-testid="custom-handler-add-field"
                  @click="addCustomField"
                >
                  <template #icon><PlusOutlined /></template>
                  添加字段（{{ customForm.fields.length }}/20）
                </a-button>
              </div>
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 任务执行日志弹窗：分页展示该任务每次执行的状态、开始时间、耗时、处理器与结果/错误信息 -->
    <a-modal v-model:open="logModal.open" :title="`任务日志 - ${logModal.jobName}`" :width="1160" :footer="null" destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <app-data-table @refresh="loadLogs"
        row-key="id"
        :columns="logColumns"
        :data-source="logModal.items"
        :loading="logModal.loading"
        :pagination="logPagination"
        :scroll="{ x: 1150 }"
        size="small"
        @change="handleLogTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'startTime'">{{ formatTime(record.startTime) }}</template>
          <template v-else-if="column.key === 'detail'">
            <span :class="{ 'log-error': record.status !== 1 }">{{ record.error || record.result || '-' }}</span>
          </template>
        </template>
      </app-data-table>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：定时任务调度配置、Cron 预览与执行日志查询 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { MinusCircleOutlined, PlusOutlined, ReloadOutlined, SearchOutlined, SettingOutlined } from '@ant-design/icons-vue';
import TaskPayloadFields from '../../../components/TaskPayloadFields.vue';
import {
  createCustomJobHandler,
  createJob,
  deleteCustomJobHandler,
  deleteJob,
  getCustomJobHandlers,
  getJobHandlers,
  getJobLogs,
  getJobs,
  pauseJob,
  previewJobCron,
  resumeJob,
  runJob,
  updateCustomJobHandler,
  updateJob,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 国际化状态与当前语言（定时任务模块核心标签已接入多语言词条）
const localeStore = useLocaleStore();
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 任务列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页定时任务列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 后端可用的任务处理器列表（name 与 description），用于处理器下拉选项与表格展示说明
const handlers = ref([]);
// 列表筛选条件：keyword 模糊匹配任务名称/Cron/处理器，status 为启用状态（undefined 表示不限）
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
// 任务状态选项：1=启用（正常调度）、0=暂停
// 选项由公共字典 job_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('job_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '暂停' },
], { valueType: 'number' });
// 处理器下拉选项：将后端处理器列表转换为 { value: name, label: name - description }
const handlerOptions = computed(() =>
  handlers.value.map((item) => ({ value: item.name, label: `${item.name} - ${item.description}` })),
);
// 处理器名称到说明文字的映射表，供表格列把 handler 渲染为“名称（说明）”
const handlerMap = computed(() => Object.fromEntries(handlers.value.map((item) => [item.name, item.description])));
// 格式化处理器展示文本：能找到说明时拼接为“名称（说明）”，否则原样返回名称
const handlerLabel = (name) => {
  const desc = handlerMap.value[name];
  return desc ? `${name}（${desc}）` : name;
};

// 表格列定义：任务名称、Cron、处理器、状态、下次执行、上次执行、执行次数与固定右侧操作列
const columns = [
  { title: '任务名称', dataIndex: 'name', key: 'name', width: 180, ellipsis: true },
  { title: '调度计划', dataIndex: 'cron', key: 'cron', width: 150, ellipsis: true },
  { title: '处理器', dataIndex: 'handler', key: 'handler', width: 230, ellipsis: true },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '下次执行', dataIndex: 'nextRunTime', key: 'nextRunTime', width: 165 },
  { title: '上次执行', dataIndex: 'lastRunTime', key: 'lastRunTime', width: 165 },
  { title: '执行次数', dataIndex: 'runCount', key: 'runCount', width: 90 },
  { title: '操作', key: 'actions', width: 300, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 任务表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 动态参数表单组件引用，提交前用于校验必填字段与 JSON 字段合法性
const payloadFieldsRef = ref();
// Cron 表达式预览结果：调用后端预览接口返回的最近若干次执行时间（已格式化为可读时间）
const cronPreview = ref([]);
// 当前选中处理器对应的元数据（含分类、风险等级、参数示例与字段定义）
const currentHandler = computed(() => handlers.value.find((item) => item.name === form.handler) || null);
// 当前处理器是否声明了动态字段：有字段时渲染配置化表单，否则回退为原始文本参数输入框
const hasHandlerFields = computed(() => (currentHandler.value?.fields || []).length > 0);
// 调度方式选项：cron 使用 5 段 Cron 表达式，interval 使用固定间隔秒数（支持秒级周期任务）
const scheduleTypeOptions = computed(() => [
  { value: 'cron', label: t('job.cronMode', 'Cron 表达式') },
  { value: 'interval', label: t('job.intervalMode', '固定间隔（秒）') },
]);
// 生成默认任务表单：默认处理器 noop、调度方式 cron、状态启用，供新增与复位使用
const emptyForm = () => ({
  name: '',
  scheduleType: 'cron',
  intervalSeconds: 10,
  cron: '',
  handler: 'noop',
  payload: '',
  status: 1,
  remark: '',
});
// 定时任务新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：名称、处理器必填；Cron 与间隔秒数按当前调度方式条件校验
const rules = {
  name: [{ required: true, message: '请输入任务名称', trigger: 'blur' }],
  scheduleType: [{ required: true, message: '请选择调度方式', trigger: 'change' }],
  cron: [
    {
      validator: (_rule, value) => {
        if (form.scheduleType !== 'cron') {
          return Promise.resolve();
        }
        return String(value || '').trim() ? Promise.resolve() : Promise.reject(new Error('请输入 Cron 表达式'));
      },
      trigger: 'blur',
    },
  ],
  intervalSeconds: [
    {
      validator: (_rule, value) => {
        if (form.scheduleType !== 'interval') {
          return Promise.resolve();
        }
        const seconds = Number(value);
        if (!Number.isInteger(seconds) || seconds < 1 || seconds > 86400) {
          return Promise.reject(new Error('执行间隔必须为 1-86400 的整数秒'));
        }
        return Promise.resolve();
      },
      trigger: 'change',
    },
  ],
  handler: [{ required: true, message: '请选择任务处理器', trigger: 'change' }],
};

// 切换调度方式时清空 Cron 预览，避免固定间隔模式残留旧预览信息
function handleScheduleTypeChange() {
  cronPreview.value = [];
}

// 加载可选任务处理器；若当前表单处理器不在列表中则回退为第一个可用处理器，失败时清空列表
async function loadHandlers() {
  try {
    handlers.value = (await getJobHandlers()) || [];
    // 当前默认处理器 noop 不在后端列表中时，自动切换为第一个可用处理器
    if (!handlers.value.some((item) => item.name === form.handler) && handlers.value.length) {
      form.handler = handlers.value[0].name;
    }
  } catch {
    handlers.value = [];
  }
}

// 分页加载定时任务：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getJobs({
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

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载任务列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字和状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 处理器切换时预填参数：声明了字段元数据的处理器用参数示例初始化，旧文本处理器清空参数避免残留无关内容
function handleHandlerChange(value) {
  const meta = handlers.value.find((item) => item.name === value);
  if (meta?.fields?.length) {
    form.payload = meta.payloadExample || '{}';
  } else {
    form.payload = '';
  }
}

// 打开新增任务弹窗：重置表单与 Cron 预览，若默认处理器不可用则选择第一个可用处理器，并按处理器元数据预填参数
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  cronPreview.value = [];
  Object.assign(form, emptyForm());
  // 默认处理器 noop 不存在时自动选择第一个可用处理器，避免下拉显示空值
  if (handlers.value.length && !handlers.value.some((item) => item.name === 'noop')) {
    form.handler = handlers.value[0].name;
  }
  const meta = handlers.value.find((item) => item.name === form.handler);
  if (meta?.fields?.length) {
    form.payload = meta.payloadExample || '{}';
  }
  modal.open = true;
}

// 打开编辑任务弹窗：清空上次 Cron 预览并把任务行数据回填到表单（保留原有参数由动态表单组件解析回填）
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  cronPreview.value = [];
  Object.assign(form, {
    name: record.name,
    scheduleType: record.scheduleType || 'cron',
    intervalSeconds: record.intervalSeconds || 10,
    cron: record.cron || '',
    handler: record.handler,
    payload: record.payload || '',
    status: record.status,
    remark: record.remark || '',
  });
  modal.open = true;
}

// 预览 Cron 表达式：校验非空后请求后端计算最近执行时间，格式化后展示在弹窗内
async function handlePreviewCron() {
  if (form.scheduleType !== 'cron') {
    return;
  }
  // Cron 为空时先提示，不发起预览请求
  if (!form.cron.trim()) {
    message.warning('请先输入 Cron 表达式');
    return;
  }
  try {
    // 调用后端解析 Cron 并返回下次执行时间列表，这里统一格式化为可读日期展示
    const data = await previewJobCron({ cron: form.cron.trim() });
    cronPreview.value = (data.nextRuns || []).map((item) => formatTime(item));
  } catch {
    cronPreview.value = [];
  }
}

// 保存定时任务：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  // 动态参数表单按字段元数据校验必填项与 JSON 字段合法性，校验失败不提交
  if (hasHandlerFields.value) {
    const error = payloadFieldsRef.value?.validate?.();
    if (error) {
      message.warning(error);
      return;
    }
  }
  modal.saving = true;
  // 组装提交数据：按调度方式提交 Cron 或固定间隔秒数，payload 与备注为空传 undefined
  const payload = {
    name: form.name.trim(),
    scheduleType: form.scheduleType,
    intervalSeconds: form.scheduleType === 'interval' ? Number(form.intervalSeconds) : undefined,
    cron: form.scheduleType === 'cron' ? form.cron.trim() : '',
    handler: form.handler,
    payload: form.payload.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createJob(payload);
      message.success('新增成功');
    } else {
      await updateJob(modal.editingId, payload);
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

// 立即执行一次任务：调用运行接口后提示并刷新列表，以更新执行次数与执行时间
async function handleRun(record) {
  try {
    await runJob(record.id);
    message.success('执行成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 暂停任务调度：调用暂停接口后提示并刷新列表状态
async function handlePause(record) {
  try {
    await pauseJob(record.id);
    message.success('已暂停');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 恢复已暂停任务的调度：调用恢复接口后提示并刷新列表状态
async function handleResume(record) {
  try {
    await resumeJob(record.id);
    message.success('已恢复');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 删除定时任务：二次确认后调用删除接口并刷新任务列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除任务「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteJob(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// ===== 自定义任务处理器管理：页面配置处理器模板，无需修改代码即可新增任务类型 =====
// 处理器管理弹窗显隐状态
const handlerModal = reactive({ open: false });
// 自定义任务处理器配置列表与加载标记
const customHandlers = ref([]);
const customHandlerLoading = ref(false);
// 自定义处理器管理表格列：名称/编码、基础执行器、分类、风险等级、字段数、状态与操作
const customHandlerColumns = [
  { title: '名称 / 编码', key: 'name', width: 230, ellipsis: true },
  { title: '基础执行器', dataIndex: 'baseHandler', key: 'baseHandler', width: 220, ellipsis: true },
  { title: '分类', dataIndex: 'category', key: 'category', width: 100 },
  { title: '风险等级', key: 'risk', width: 100 },
  { title: '参数字段', key: 'fields', width: 100 },
  { title: '状态', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 120 },
];
// 基础执行器下拉选项：只列出内置/插件处理器，禁止自定义处理器嵌套引用自定义处理器
const baseHandlerOptions = computed(() =>
  handlers.value
    .filter((item) => !item.isCustom)
    .map((item) => ({ value: item.name, label: `${item.name} - ${item.description}` })),
);
// 风险等级中文标签与颜色映射，与主列表处理器风险展示保持一致
const riskLabel = (risk) => ({ low: '低风险', medium: '中风险', high: '高风险' }[risk] || '低风险');
const riskColor = (risk) => ({ low: 'default', medium: 'orange', high: 'red' }[risk] || 'default');
// 自定义字段可选类型：决定新建任务时的输入控件形态
// json 类型在任务表单中渲染为键值对表单（无需用户手写 JSON），下拉显示名使用业务语言“键值对象”
const fieldTypeOptions = [
  { value: 'string', label: '单行文本' },
  { value: 'textarea', label: '多行文本' },
  { value: 'number', label: '数字' },
  { value: 'boolean', label: '布尔开关' },
  { value: 'select', label: '下拉选择' },
  { value: 'json', label: '键值对象（键值对）' },
];
// 自定义处理器启用状态选项
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const customStatusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 自定义处理器编辑弹窗状态、表单实例与表单数据
const customModal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const customFormRef = ref();
// 参数模板动态表单引用：提交前调用 validate() 校验模板字段的必填与行级错误
const customTemplateRef = ref();
// 空表单工厂：默认绑定第一个可用基础执行器，状态启用，提供空的模板与字段列表
const emptyCustomForm = () => ({
  code: '',
  name: '',
  baseHandler: baseHandlerOptions.value[0]?.value || '',
  category: '自定义',
  status: 1,
  description: '',
  payloadTemplate: '',
  fields: [],
  sort: 0,
});
const customForm = reactive(emptyCustomForm());
// 当前选中基础执行器的元数据（语言风险等级展示与示例模板填充）
const customBaseMeta = computed(() => handlers.value.find((item) => item.name === customForm.baseHandler) || null);
// 自定义处理器表单校验规则：编码格式、显示名称与基础执行器必填
const customRules = {
  code: [
    { required: true, message: '请输入处理器编码', trigger: 'blur' },
    {
      pattern: /^[a-z][a-z0-9_-]{1,63}$/,
      message: '小写字母开头，仅允许小写字母、数字、下划线和短横线（2-64 位）',
      trigger: 'blur',
    },
  ],
  name: [{ required: true, message: '请输入显示名称', trigger: 'blur' }],
  baseHandler: [{ required: true, message: '请选择基础执行器', trigger: 'change' }],
};

// 打开处理器管理弹窗并加载自定义处理器列表
function openHandlerManager() {
  handlerModal.open = true;
  loadCustomHandlers();
}

// 加载全部未删除自定义任务处理器配置，失败时保持原列表并交由拦截器提示
async function loadCustomHandlers() {
  customHandlerLoading.value = true;
  try {
    customHandlers.value = (await getCustomJobHandlers()) || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    customHandlerLoading.value = false;
  }
}

// 填入当前基础执行器的参数示例模板，便于用户在此基础上加入 {{字段名}} 占位符
function fillCustomTemplateExample() {
  const meta = customBaseMeta.value;
  if (!meta) {
    message.warning('请先选择基础执行器');
    return;
  }
  customForm.payloadTemplate = meta.payloadExample || '{}';
}

// 切换基础执行器时同步更新风险提示并用新执行器的示例模板初始化参数模板
function handleCustomBaseChange() {
  const meta = customBaseMeta.value;
  customForm.payloadTemplate = meta?.payloadExample || '{}';
}

// 打开新增自定义处理器弹窗：重置表单并预填默认基础执行器的示例模板
function openCustomHandlerCreate() {
  customModal.mode = 'create';
  customModal.editingId = null;
  Object.assign(customForm, emptyCustomForm());
  customForm.payloadTemplate = customBaseMeta.value?.payloadExample || '';
  customModal.open = true;
}

// 打开编辑自定义处理器弹窗：回填基础配置并把字段选项数组还原为逗号分隔文本
function openCustomHandlerEdit(record) {
  customModal.mode = 'edit';
  customModal.editingId = record.id;
  Object.assign(customForm, {
    code: record.code,
    name: record.name,
    baseHandler: record.baseHandler,
    category: record.category || '自定义',
    status: record.status,
    description: record.description || '',
    payloadTemplate: record.payloadTemplate || '',
    sort: record.sort || 0,
    fields: (record.fields || []).map((field) => ({
      key: field.key || '',
      label: field.label || '',
      type: field.type || 'string',
      required: !!field.required,
      placeholder: field.placeholder || '',
      optionsText: (field.options || []).join(','),
      help: field.help || '',
    })),
  });
  customModal.open = true;
}

// 添加一个空参数字段行，最多允许 20 个字段
function addCustomField() {
  if (customForm.fields.length >= 20) {
    return;
  }
  customForm.fields.push({ key: '', label: '', type: 'string', required: false, placeholder: '', optionsText: '', help: '' });
}

// 删除指定索引的参数字段行
function removeCustomField(index) {
  customForm.fields.splice(index, 1);
}

// 保存自定义处理器：先校验基础表单与参数模板结构化表单，再校验字段定义并调用新增/编辑接口，
// 成功后刷新处理器列表与任务下拉选项（参数模板由结构化表单序列化为对象 JSON 字符串）。
async function handleCustomHandlerSave() {
  try {
    await customFormRef.value.validate();
  } catch {
    return;
  }
  // 参数模板有字段时校验结构化模板表单中的必填项与键值行错误
  if (customBaseMeta.value && (customBaseMeta.value.fields || []).length) {
    const templateError = customTemplateRef.value?.validate?.();
    if (templateError) {
      message.warning(`参数模板：${templateError}`);
      return;
    }
  }
  const templateText = (customForm.payloadTemplate || '').trim();
  // 组件序列化的空对象视为未填写模板，保持“留空时原样传递任务参数”的语义
  const normalizedTemplate = templateText && templateText !== '{}' ? templateText : undefined;
  if (normalizedTemplate) {
    try {
      const parsed = JSON.parse(normalizedTemplate);
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        throw new Error('not object');
      }
    } catch {
      message.warning('参数模板格式不正确，请检查各字段填写内容');
      return;
    }
  }
  const seenKeys = new Set();
  const fields = [];
  for (let index = 0; index < customForm.fields.length; index += 1) {
    const field = customForm.fields[index];
    const key = (field.key || '').trim();
    const label = (field.label || '').trim();
    if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(key)) {
      message.warning(`第 ${index + 1} 个字段键名不合法：需以字母或下划线开头，仅含字母、数字和下划线`);
      return;
    }
    if (seenKeys.has(key.toLowerCase())) {
      message.warning(`字段键名重复：${key}`);
      return;
    }
    seenKeys.add(key.toLowerCase());
    if (!label) {
      message.warning(`第 ${index + 1} 个字段缺少显示名称`);
      return;
    }
    const type = field.type || 'string';
    let options;
    if (type === 'select') {
      options = (field.optionsText || '')
        .split(',')
        .map((item) => item.trim())
        .filter((item) => item.length > 0);
      if (!options.length) {
        message.warning(`下拉字段「${label}」至少填写一个选项`);
        return;
      }
    }
    fields.push({
      key,
      label,
      type,
      required: !!field.required,
      placeholder: (field.placeholder || '').trim() || undefined,
      options,
      help: field.help || undefined,
    });
  }
  const payload = {
    code: (customForm.code || '').trim(),
    name: (customForm.name || '').trim(),
    description: (customForm.description || '').trim() || undefined,
    category: (customForm.category || '').trim() || '自定义',
    baseHandler: customForm.baseHandler,
    payloadTemplate: normalizedTemplate,
    fields,
    status: customForm.status === 1 ? 1 : 0,
    sort: customForm.sort || 0,
  };
  customModal.saving = true;
  try {
    if (customModal.mode === 'create') {
      await createCustomJobHandler(payload);
      message.success('创建成功');
    } else {
      await updateCustomJobHandler(customModal.editingId, payload);
      message.success('修改成功');
    }
    customModal.open = false;
    await loadCustomHandlers();
    await loadHandlers();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    customModal.saving = false;
  }
}

// 删除自定义处理器：二次确认后调用删除接口并刷新处理器列表与任务下拉选项
function handleCustomHandlerDelete(record) {
  Modal.confirm({
    title: `确认删除自定义处理器「${record.name}」？`,
    content: '删除后使用该处理器的已有定时任务将无法继续执行，请先调整相关任务。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteCustomJobHandler(record.id);
        message.success('删除成功');
        await loadCustomHandlers();
        await loadHandlers();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 任务日志弹窗状态：open 显隐、loading 加载中、items 日志列表、jobId/jobName 记录查看目标
const logModal = reactive({ open: false, loading: false, items: [], jobId: null, jobName: '' });
// 日志弹窗分页配置：固定每页条数不支持切换，total 为接口返回的总日志数
const logPagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: false,
  showTotal: (total) => `共 ${total} 条`,
});
// 任务日志列定义：状态、开始时间、耗时(ms)、处理器与结果/错误详情
const logColumns = [
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '开始时间', dataIndex: 'startTime', key: 'startTime', width: 170 },
  { title: '耗时(ms)', dataIndex: 'durationMs', key: 'durationMs', width: 100 },
  { title: '处理器', dataIndex: 'handler', key: 'handler', width: 160 },
  { title: '参数摘要', dataIndex: 'requestSummary', key: 'requestSummary', width: 220, ellipsis: true },
  { title: '结果/错误', dataIndex: 'detail', key: 'detail', ellipsis: true },
];

// 按任务 ID 与日志分页参数加载任务执行日志，异常由拦截器提示
async function loadLogs() {
  logModal.loading = true;
  try {
    const data = await getJobLogs({
      pageIndex: logPagination.current,
      pageSize: logPagination.pageSize,
      jobId: logModal.jobId,
    });
    logModal.items = data.items || [];
    logPagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    logModal.loading = false;
  }
}

// 打开指定任务的日志弹窗：记录任务 ID/名称，重置到第一页并加载日志
function openLogs(record) {
  logModal.jobId = record.id;
  logModal.jobName = record.name;
  logPagination.current = 1;
  logModal.open = true;
  loadLogs();
}

// 日志弹窗翻页时同步页码并重新加载当前任务的执行日志
function handleLogTableChange(pager) {
  logPagination.current = pager.current;
  loadLogs();
}

// 页面挂载后先加载处理器选项，再加载任务列表
onMounted(async () => {
  await loadHandlers();
  await loadData();
});
</script>

<style scoped>
.cron-row {
  display: flex;
  gap: 8px;
}
.cron-preview {
  margin-top: 6px;
  font-size: 12px;
  line-height: 1.5;
  color: var(--lx-text-secondary);
}
.interval-tip {
  margin-top: 0;
  padding: 8px 10px;
  border-radius: 6px;
  background: var(--lx-bg-subtle, rgba(128, 128, 128, 0.08));
}
.log-error {
  color: #ff4d4f;
}
.handler-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-top: 6px;
}
.handler-risk-tip {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.task-payload-header {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 8px;
  margin: 2px 0 10px;
  padding-top: 12px;
  border-top: 1px solid var(--lx-border-secondary, rgba(128, 128, 128, 0.18));
}
.task-payload-title {
  font-size: 14px;
  font-weight: 600;
  color: var(--lx-text);
}
.task-payload-hint {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.handler-manager-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 12px;
}
.handler-manager-tip {
  font-size: 12px;
  line-height: 1.6;
  color: var(--lx-text-secondary);
}
.handler-name-cell {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.handler-display-name {
  color: var(--lx-text);
}
.handler-code {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.handler-template-help {
  margin-bottom: 8px;
  font-size: 12px;
  line-height: 1.6;
  color: var(--lx-text-secondary);
}
.handler-base-meta {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  margin-left: 6px;
}
.handler-template-tools {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
  margin-top: 2px;
}
/* 当前模板只读预览：等宽小字展示由表单自动组装出的参数模板，便于管理员确认 */
.handler-template-preview {
  font-family: Consolas, Monaco, 'Courier New', monospace;
  font-size: 12px;
  line-height: 1.5;
  color: var(--lx-text-secondary);
  word-break: break-all;
}
.handler-field-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.handler-field-row {
  padding: 8px;
  border: 1px dashed var(--lx-border-secondary, rgba(128, 128, 128, 0.25));
  border-radius: 6px;
  background: var(--lx-bg-subtle, transparent);
}
.handler-field-subrow {
  margin-top: 8px;
}
</style>
