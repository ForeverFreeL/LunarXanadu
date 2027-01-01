<!--
  页面说明：系统管理 - 打印模板管理页（src/LunarXanadu.Frontend/src/views/system/print/index.vue）
  对应后端：/system/print-templates 系列接口（分页列表、创建、更新、删除、模板渲染、PDF 渲染、
            可绑定菜单清单、菜单数据源字段与样例数据、设计器即时预览）
  核心流程：支持“可视化设计”与“HTML模板（兼容旧版）”两种模式；
            可视化设计通过绑定已配置数据表/数据库视图的页面菜单，读取字段后配置纸张、标题、
            信息区字段、明细表格列与页脚，实时预览并保存 layoutConfig，打印时由后端按数据源渲染；
            旧版 HTML 模板保留 {{变量}} 占位符渲染，预览弹窗按模板内容自动识别占位符并生成变量键值行，
            支持浏览器打印与服务端导出 PDF（变量区仅在旧版 HTML 模板模式显示）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 打印模板查询栏：按模板名称/编码关键字与状态筛选；新增模板按钮位于表格工具栏左侧并受 system:print:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="模板名称 / 编码"
            allow-clear
            style="width: 220px"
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

      <!-- 打印模板分页表格：展示模板名称、编码、类型、绑定菜单、备注、状态与创建时间，操作列按权限提供预览打印、编辑与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1180 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:print:create')" type="primary" data-testid="print-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增模板
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'mode'">
            <a-tag :color="record.layoutConfig ? 'blue' : 'default'">{{ record.layoutConfig ? '可视化设计' : 'HTML模板' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'boundMenu'">
            <span>{{ menuNameOf(record.menuId) }}</span>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:print:render')" type="link" size="small" data-testid="print-preview" @click="openPreview(record)">
                预览打印
              </a-button>
              <a-button v-if="can('system:print:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:print:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 打印模板编辑弹窗：顶部为基本信息与模板模式切换，下方按模式展示可视化设计器或旧版 HTML 编辑区 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增打印模板' : '编辑打印模板'"
      width="1160px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="8">
            <a-form-item label="模板名称" required>
              <a-input v-model:value="form.name" :maxlength="128" data-testid="print-name" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="模板编码" required>
              <a-input v-model:value="form.code" :maxlength="64" placeholder="字母、数字、下划线和短横线" data-testid="print-code" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="模板模式">
              <a-radio-group v-model:value="form.mode" option-type="button" data-testid="print-mode">
                <a-radio-button value="design">可视化设计</a-radio-button>
                <a-radio-button value="html">HTML模板</a-radio-button>
              </a-radio-group>
            </a-form-item>
          </a-col>
        </a-row>

        <!-- 备注与状态：紧跟模板基础信息行下方、位于设计器上方，备注在前状态在后，保存时随模板一并提交 -->
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="备注">
              <a-input v-model:value="form.remark" :maxlength="500" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
        </a-row>

        <!-- 可视化设计器：左侧字段面板、中间布局配置、右侧实时预览 -->
        <div v-if="form.mode === 'design'" class="designer" data-testid="print-designer">
          <div class="designer-head">
            <div class="designer-head-item">
              <span class="designer-label">绑定菜单</span>
              <a-select
                v-model:value="form.menuId"
                show-search
                allow-clear
                :loading="designer.menusLoading"
                :options="menuOptions"
                option-filter-prop="label"
                placeholder="选择已绑定数据表/视图的页面菜单"
                style="width: 360px"
                data-testid="print-menu-select"
                @change="onMenuSelectChange"
              />
            </div>
            <div v-if="designer.source" class="designer-source">
              数据源：{{ designer.source.bindings?.length || 0 }} 个绑定
              <template v-for="binding in designer.source.bindings || []" :key="binding.name">
                <span class="designer-source-binding">
                  {{ binding.name }}={{ binding.dataSourceName }}（{{ binding.fields?.length || 0 }} 字段）
                </span>
              </template>
            </div>
            <div class="designer-head-actions">
              <a-button size="small" :loading="designer.previewLoading" data-testid="print-refresh-preview" @click="renderDesignPreview">刷新预览</a-button>
            </div>
          </div>

          <div class="designer-body">
            <!-- 字段面板：展示绑定数据源的全部字段，可点击或拖拽加入信息区或明细表格 -->
            <div class="designer-panel field-panel">
              <div class="designer-panel-title">字段面板</div>
              <div v-if="!form.menuId" class="designer-empty">请先选择绑定菜单，菜单需在“菜单管理 - 数据绑定”配置数据表或视图</div>
              <div v-else-if="!designer.source?.bindings?.length" class="designer-empty">当前菜单暂无字段元数据</div>
              <div v-else class="field-list" data-testid="print-field-list">
                <!-- 按主表/表体绑定分组展示字段；表体字段使用“绑定名称.字段名”组合键加入信息区 -->
                <div v-for="binding in designer.source.bindings" :key="binding.name" class="field-group">
                  <div class="field-group-head">
                    <span class="field-group-name">{{ binding.name }}</span>
                    <a-tag :color="binding.isMaster ? 'blue' : 'purple'" style="margin: 0">{{ binding.isMaster ? '主表' : '表体' }}</a-tag>
                    <span class="field-group-source">{{ binding.dataSourceName }}</span>
                  </div>
                  <div v-if="!binding.fields?.length" class="designer-empty small">暂无字段</div>
                  <div
                    v-for="field in binding.fields"
                    :key="`${binding.name}.${field.name}`"
                    class="field-item"
                    draggable="true"
                    @dragstart="onFieldDragStart($event, binding, field)"
                  >
                    <div class="field-item-main">
                      <span class="field-name">{{ field.name }}</span>
                      <span class="field-comment">{{ field.comment || field.dataType }}</span>
                    </div>
                    <div class="field-item-actions">
                      <a-tooltip :title="binding.isMaster ? '加入信息区' : `加入信息区（字段键：${binding.name}.${field.name}）`">
                        <a-button size="small" type="link" data-testid="print-add-info" @click="addInfoField(binding, field)">+信息</a-button>
                      </a-tooltip>
                      <a-tooltip :title="`加入明细表格（数据源：${binding.name}）`">
                        <a-button size="small" type="link" data-testid="print-add-column" @click="addTableColumn(binding, field)">+表格</a-button>
                      </a-tooltip>
                    </div>
                  </div>
                </div>
              </div>
            </div>

            <!-- 中间配置区：纸张与页脚、信息区字段、明细表格列 -->
            <div class="designer-panel config-panel">
              <div class="designer-panel-title">纸张与标题</div>
              <a-row :gutter="10">
                <a-col :span="8">
                  <div class="designer-label">纸张大小</div>
                  <a-select v-model:value="form.layout.paperSize" :options="paperOptions" style="width: 100%" />
                </a-col>
                <a-col :span="8">
                  <div class="designer-label">纸张方向</div>
                  <a-select v-model:value="form.layout.orientation" :options="orientationOptions" style="width: 100%" />
                </a-col>
                <a-col :span="8">
                  <div class="designer-label">页边距（毫米）</div>
                  <a-input-number v-model:value="form.layout.marginMm" :min="5" :max="40" style="width: 100%" />
                </a-col>
              </a-row>
              <a-row :gutter="10" style="margin-top: 10px">
                <a-col :span="12">
                  <div class="designer-label">打印标题（支持 &#123;字段名&#125; 占位符）</div>
                  <a-input v-model:value="form.layout.title" :maxlength="200" placeholder="如：销售订单打印" />
                </a-col>
                <a-col :span="12">
                  <div class="designer-label">页脚文本</div>
                  <a-input v-model:value="form.layout.footerText" :maxlength="500" placeholder="如：本单据仅供内部使用" />
                </a-col>
              </a-row>
              <div class="designer-switches">
                <span>显示打印时间 <a-switch v-model:checked="form.layout.showPrintTime" size="small" /></span>
                <span>显示页码 <a-switch v-model:checked="form.layout.showPageNumber" size="small" /></span>
              </div>

              <!-- 信息区字段配置：两列网格输出，取单条记录字段值 -->
              <div class="designer-section-head">
                <span class="designer-panel-title">信息区字段（{{ form.layout.infoFields.length }}）</span>
                <span class="designer-tip">可在左侧字段面板点击“+信息”或拖拽到本区域</span>
              </div>
              <div class="drop-zone" data-testid="print-info-fields" @dragover.prevent @drop="onDropInfo">
                <div v-if="!form.layout.infoFields.length" class="designer-empty small">暂未配置信息区字段</div>
                <div v-for="(item, index) in form.layout.infoFields" :key="`info-${index}-${item.field}`" class="config-row info-row">
                  <span class="config-field">{{ item.field }}</span>
                  <a-input v-model:value="item.label" size="small" placeholder="显示标签" />
                  <a-button size="small" type="text" :disabled="index === 0" @click="moveItem(form.layout.infoFields, index, -1)">↑</a-button>
                  <a-button size="small" type="text" :disabled="index === form.layout.infoFields.length - 1" @click="moveItem(form.layout.infoFields, index, 1)">↓</a-button>
                  <a-button size="small" type="text" danger @click="form.layout.infoFields.splice(index, 1)">删除</a-button>
                </div>
              </div>

              <!-- 明细表格列配置：支持选择数据源绑定（主表/表体）、列标题、相对列宽、对齐、排序与删除 -->
              <div class="designer-section-head">
                <span class="designer-panel-title">明细表格列（{{ form.layout.tableColumns.length }}）</span>
                <span class="designer-tip">多行记录逐行输出，超出页面自动分页</span>
              </div>
              <div class="designer-table-source">
                <span class="designer-label">明细表格数据源</span>
                <a-select
                  v-model:value="form.layout.tableBinding"
                  size="small"
                  :options="tableBindingOptions"
                  placeholder="选择明细表格数据源"
                  style="width: 230px"
                  data-testid="print-table-binding"
                  @change="onTableBindingChange"
                />
                <span class="designer-tip">选择表体后自动按关联字段读取当前主表记录对应的明细行</span>
              </div>
              <div class="drop-zone table-zone" data-testid="print-table-columns" @dragover.prevent @drop="onDropTable">
                <div v-if="!form.layout.tableColumns.length" class="designer-empty small">暂未配置明细表格列</div>
                <div class="config-row table-row">
                  <span class="col-head">字段</span>
                  <span class="col-head">列标题</span>
                  <span class="col-head">宽度</span>
                  <span class="col-head">对齐</span>
                  <span class="col-head"></span>
                </div>
                <div v-for="(col, index) in form.layout.tableColumns" :key="`col-${index}-${col.field}`" class="config-row table-row">
                  <span class="config-field">{{ col.field }}</span>
                  <a-input v-model:value="col.label" size="small" placeholder="列标题" />
                  <a-input-number v-model:value="col.width" size="small" :min="1" :max="100" style="width: 100%" />
                  <a-select v-model:value="col.align" size="small" :options="alignOptions" style="width: 100%" />
                  <span class="row-actions">
                    <a-button size="small" type="text" :disabled="index === 0" @click="moveItem(form.layout.tableColumns, index, -1)">↑</a-button>
                    <a-button size="small" type="text" :disabled="index === form.layout.tableColumns.length - 1" @click="moveItem(form.layout.tableColumns, index, 1)">↓</a-button>
                    <a-button size="small" type="text" danger @click="form.layout.tableColumns.splice(index, 1)">删</a-button>
                  </span>
                </div>
              </div>
            </div>

            <!-- 右侧实时预览：调用后端设计器预览接口按当前配置与数据源渲染 HTML -->
            <div class="designer-panel preview-panel">
              <div class="designer-panel-title">实时预览</div>
              <div v-if="designer.previewError" class="designer-empty">{{ designer.previewError }}</div>
              <iframe
                v-else
                class="designer-preview-frame"
                title="设计器实时预览"
                :srcdoc="designer.previewHtml"
                data-testid="print-design-preview"
              />
            </div>
          </div>
        </div>

        <!-- 旧版 HTML 模板编辑区：保持 {{变量}} 占位符渲染方式兼容 -->
        <template v-else>
          <a-form-item label="模板内容（HTML，支持 {{变量}} 占位符）" required>
            <a-textarea
              v-model:value="form.content"
              :rows="12"
              :maxlength="50000"
              placeholder="<h1>{{title}}</h1><p>姓名：{{name}}</p>"
              data-testid="print-content"
            />
          </a-form-item>
        </template>
      </a-form>
    </a-modal>

    <!-- 打印预览弹窗：旧版 HTML 模板显示变量键值编辑区，可视化模板可输入记录 ID；均支持渲染、浏览器打印与导出 PDF -->
    <a-modal
      v-model:open="preview.open"
      :title="`打印预览：${preview.template?.name || ''}`"
      width="1160px"
      destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <!-- 旧版 HTML 模板变量区：仅在没有可视化布局配置时显示，扫描模板占位符自动生成变量行 -->
      <div v-if="!preview.template?.layoutConfig" class="preview-variables" data-testid="print-variables-panel">
        <div class="preview-variables-tip">
          已根据模板 HTML 内容中的占位符自动生成打印变量，可修改示例值、补充或删除变量后再渲染
        </div>
        <key-value-editor
          ref="printVariablesRef"
          v-model="preview.variables"
          testid="print-variables"
          key-placeholder="变量名，如 name"
          value-placeholder="变量值"
          add-label="添加变量"
          empty-text="模板中没有需要替换的变量，可直接渲染"
          hint="变量名对应模板中的占位符名称，渲染时会用变量值替换模板中的对应占位符"
        />
      </div>
      <div class="toolbar">
        <div class="toolbar-left" style="flex: 1">
          <!-- 可视化模板记录选择：按记录 ID 渲染单条记录，留空预览数据源前 50 条 -->
          <a-input
            v-if="preview.template?.layoutConfig"
            v-model:value="preview.recordId"
            placeholder="记录 ID（留空按数据源前 50 条预览）"
            allow-clear
            style="width: 280px"
            data-testid="print-record-id"
          />
        </div>
        <div>
          <a-button type="primary" data-testid="print-render" @click="renderPreview">渲染</a-button>
          <a-button data-testid="print-do" @click="printFrame">浏览器打印</a-button>
          <a-button :loading="preview.exporting" data-testid="print-pdf" @click="exportPdf">导出 PDF</a-button>
        </div>
      </div>
      <!-- 打印预览 iframe：srcdoc 加载后端渲染后的完整 HTML，隔离页面样式并作为浏览器打印目标 -->
      <iframe ref="previewFrame" class="print-frame" title="打印预览" :srcdoc="preview.html" data-testid="print-frame" />
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：打印模板 CRUD、可视化设计器字段配置与实时预览、旧版变量渲染、浏览器打印与 PDF 导出 =====
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createPrintTemplate,
  deletePrintTemplate,
  getPrintableMenus,
  getPrintMenuSource,
  getPrintTemplates,
  previewPrintDesign,
  renderPrintPdf,
  renderPrintTemplate,
  updatePrintTemplate,
} from '../../../api/ecosystem';
import { useUserStore } from '../../../stores/user';
import { useDictOptions } from '../../../composables/useDictOptions.js';
import { formatTime } from '../../../utils/format';
// 打印变量键值对编辑器与占位符识别工具：替代旧版 JSON 变量文本域。
import KeyValueEditor from '../../../components/KeyValueEditor.vue';
import { buildVariablesFromPlaceholders } from '../../../utils/structuredJson';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 打印模板列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页打印模板列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配模板名称/编码，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 模板状态选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 纸张大小与方向、对齐方式选项
const paperOptions = [
  { value: 'A4', label: 'A4（210 × 297 毫米）' },
  { value: 'A5', label: 'A5（148 × 210 毫米）' },
  { value: 'LETTER', label: 'Letter（216 × 279 毫米）' },
];
const orientationOptions = [
  { value: 'portrait', label: '纵向' },
  { value: 'landscape', label: '横向' },
];
const alignOptions = [
  { value: 'left', label: '左对齐' },
  { value: 'center', label: '居中' },
  { value: 'right', label: '右对齐' },
];
// 模板列表列定义：模板名称、编码、类型、绑定菜单、备注、状态、创建时间与固定右侧操作列
const columns = [
  { title: '模板名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '模板编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '类型', key: 'mode', width: 110 },
  { title: '绑定菜单', key: 'boundMenu', width: 140, ellipsis: true },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '状态', key: 'status', width: 80 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];
// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 新建 HTML 模板预置的示例内容：包含基础打印样式及 {{title}}/{{name}}/{{date}}/{{amount}} 占位符
const defaultContent =
  '<style>body{font-family:sans-serif;padding:24px} h1{font-size:22px} table{width:100%;border-collapse:collapse} td,th{border:1px solid #999;padding:6px 10px}</style>\n' +
  '<h1>{{title}}</h1>\n' +
  '<p>姓名：{{name}}</p>\n' +
  '<p>日期：{{date}}</p>\n' +
  '<p>金额：{{amount}}</p>';
// 生成默认可视化布局配置，避免编辑时字段缺失
const defaultLayout = () => ({
  paperSize: 'A4',
  orientation: 'portrait',
  marginMm: 12,
  title: '',
  infoFields: [],
  tableBinding: undefined,
  tableColumns: [],
  footerText: '',
  showPrintTime: true,
  showPageNumber: true,
});
// 打印模板新增/编辑表单：mode 为 design 可视化设计 / html 兼容旧版；旧版默认启用并预填示例 HTML
const form = reactive({
  name: '',
  code: '',
  remark: '',
  status: 1,
  mode: 'html',
  content: defaultContent,
  menuId: undefined,
  layout: defaultLayout(),
});
// 设计器状态：可绑定菜单清单、当前菜单数据源、实时预览 HTML 与加载标记
const designer = reactive({
  menus: [],
  menusLoading: false,
  source: null,
  previewHtml: '',
  previewLoading: false,
  previewError: '',
});
// 可绑定菜单下拉选项：展示菜单名称与主表数据源类型/名称
const menuOptions = computed(() =>
  designer.menus.map((item) => ({
    value: item.id,
    label: `${item.name}（${item.dataSourceType === 'view' ? '视图' : '表'}：${item.dataSourceName}${item.bindingCount > 1 ? ` 等 ${item.bindingCount} 个绑定` : ''}）`,
  })),
);
// 明细表格数据源选项：来自当前绑定菜单的主表与表体绑定名称
const tableBindingOptions = computed(() =>
  (designer.source?.bindings || []).map((binding) => ({
    value: binding.name,
    label: `${binding.name}（${binding.isMaster ? '主表' : '表体'}：${binding.dataSourceName}）`,
  })),
);
// 设计器预览防抖定时器：连续修改布局配置时合并预览请求
let previewTimer = null;

// 根据菜单 ID 在可绑定菜单清单中查找名称，供列表展示
function menuNameOf(menuId) {
  if (!menuId) return '-';
  return designer.menus.find((item) => item.id === menuId)?.name || `#${menuId}`;
}
// 加载可绑定菜单清单（页签初始化与弹窗打开时调用）
async function loadPrintableMenus() {
  if (designer.menusLoading) return;
  designer.menusLoading = true;
  try {
    designer.menus = (await getPrintableMenus()) || [];
  } catch {
    designer.menus = [];
  } finally {
    designer.menusLoading = false;
  }
}
// 分页加载打印模板：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getPrintTemplates({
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
// 表格分页变化时同步页码与每页条数并重新加载模板列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车：回到第一页按当前条件重新加载模板列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 清空关键字与状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 重置设计器状态与数据源
function resetDesigner() {
  sourceLoadingMenuId = null;
  designer.source = null;
  designer.previewHtml = '';
  designer.previewError = '';
}
// 打开新增模板弹窗：默认旧版 HTML 模式兼容历史用法，可切换为可视化设计
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, {
    name: '',
    code: '',
    remark: '',
    status: 1,
    mode: 'html',
    content: defaultContent,
    menuId: undefined,
    layout: defaultLayout(),
  });
  resetDesigner();
  modal.open = true;
  loadPrintableMenus();
}
// 打开编辑模板弹窗：回显模板行数据，结构化模板进入可视化设计模式并加载对应菜单数据源
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  const hasLayout = !!record.layoutConfig;
  Object.assign(form, {
    name: record.name,
    code: record.code,
    remark: record.remark || '',
    status: record.status,
    mode: hasLayout ? 'design' : 'html',
    content: record.content || '',
    menuId: record.menuId || undefined,
    layout: hasLayout
      ? {
          ...defaultLayout(),
          ...record.layoutConfig,
          infoFields: (record.layoutConfig.infoFields || []).map((x) => ({ ...x })),
          tableColumns: (record.layoutConfig.tableColumns || []).map((x) => ({ ...x })),
        }
      : defaultLayout(),
  });
  resetDesigner();
  modal.open = true;
  loadPrintableMenus();
  if (hasLayout && form.menuId) {
    loadMenuSource(form.menuId);
  }
}
// 正在加载数据源的菜单 ID：防止编辑回显与监听器同时触发重复请求
let sourceLoadingMenuId = null;
// 加载绑定菜单的数据源字段与示例数据
async function loadMenuSource(menuId) {
  if (!menuId) {
    designer.source = null;
    designer.previewHtml = '';
    return;
  }
  if (sourceLoadingMenuId === menuId || designer.source?.menuId === menuId) return;
  sourceLoadingMenuId = menuId;
  try {
    const raw = await getPrintMenuSource(menuId);
    // 兼容旧接口未返回 bindings 的场景：按单主表结构补齐分组字段。
    if (!Array.isArray(raw?.bindings) || raw.bindings.length === 0) {
      raw.bindings = [
        {
          name: '主表',
          isMaster: true,
          dataSourceType: raw.dataSourceType || '',
          dataSourceName: raw.dataSourceName || '',
          fields: raw.fields || [],
          sampleRows: raw.sampleRows || [],
        },
      ];
    }
    designer.source = raw;
    normalizeTableBindingSelection();
    renderDesignPreview();
  } catch {
    designer.source = null;
  } finally {
    if (sourceLoadingMenuId === menuId) sourceLoadingMenuId = null;
  }
}
// 用户切换绑定菜单时清空原菜单的字段布局配置，防止旧字段引用影响新菜单绑定校验
function onMenuSelectChange() {
  form.layout.infoFields = [];
  form.layout.tableColumns = [];
  form.layout.tableBinding = undefined;
}
// 规范化明细表格数据源选择：当前选择不存在时默认切回主表绑定，避免配置丢失后预览报错
function normalizeTableBindingSelection() {
  const bindings = designer.source?.bindings || [];
  if (!bindings.length) return;
  if (!bindings.some((binding) => binding.name === form.layout.tableBinding)) {
    form.layout.tableBinding = (bindings.find((binding) => binding.isMaster) || bindings[0]).name;
  }
}
// 切换明细表格数据源：原有列属于旧数据源，清空列配置并提示重新选择
function onTableBindingChange() {
  if (form.layout.tableColumns.length > 0) {
    form.layout.tableColumns = [];
    message.info('已切换明细表格数据源，请重新选择表格列');
  }
}
// 将绑定字段加入信息区：主表使用字段原名，表体使用“绑定名称.字段名”避免多表同名字段冲突
function addInfoField(binding, field) {
  const fieldKey = binding.isMaster ? field.name : `${binding.name}.${field.name}`;
  if (form.layout.infoFields.some((x) => x.field === fieldKey)) {
    message.info('信息区已包含该字段');
    return;
  }
  const label = binding.isMaster ? field.comment || field.name : `${binding.name}-${field.comment || field.name}`;
  form.layout.infoFields.push({ field: fieldKey, label });
}
// 将绑定字段加入明细表格列：若当前表格数据源不同则切换数据源并清空旧列，保证列字段来自同一绑定
function addTableColumn(binding, field) {
  if (form.layout.tableBinding !== binding.name) {
    form.layout.tableBinding = binding.name;
    form.layout.tableColumns = [];
  }
  if (form.layout.tableColumns.some((x) => x.field === field.name)) {
    message.info('明细表格已包含该字段');
    return;
  }
  form.layout.tableColumns.push({ field: field.name, label: field.comment || field.name, width: 20, align: 'left' });
}
// 拖拽字段：记录当前拖拽的绑定与字段对象供放置区域读取
let draggingField = null;
function onFieldDragStart(event, binding, field) {
  draggingField = { binding, field };
  event.dataTransfer?.setData('text/plain', `${binding.name}.${field.name}`);
}
// 放置到信息区
function onDropInfo() {
  if (draggingField) addInfoField(draggingField.binding, draggingField.field);
  draggingField = null;
}
// 放置到明细表格
function onDropTable() {
  if (draggingField) addTableColumn(draggingField.binding, draggingField.field);
  draggingField = null;
}
// 上移/下移配置项
function moveItem(list, index, offset) {
  const target = index + offset;
  if (target < 0 || target >= list.length) return;
  const [item] = list.splice(index, 1);
  list.splice(target, 0, item);
}
// 组装预览与保存使用的布局配置，去除 Vue 响应式包装并清理空标签
function buildLayoutPayload() {
  return {
    paperSize: form.layout.paperSize,
    orientation: form.layout.orientation,
    marginMm: Number(form.layout.marginMm) || 12,
    title: form.layout.title?.trim() || null,
    infoFields: form.layout.infoFields.map((x) => ({ field: x.field, label: x.label?.trim() || null })),
    tableBinding: form.layout.tableBinding || null,
    tableColumns: form.layout.tableColumns.map((x) => ({
      field: x.field,
      label: x.label?.trim() || null,
      width: Number(x.width) || 20,
      align: x.align || 'left',
    })),
    footerText: form.layout.footerText?.trim() || null,
    showPrintTime: !!form.layout.showPrintTime,
    showPageNumber: !!form.layout.showPageNumber,
  };
}
// 设计器即时预览：调用后端渲染接口并按纸张配置生成完整 HTML 供 iframe 展示
async function renderDesignPreview() {
  if (!form.menuId) {
    designer.previewHtml = '';
    designer.previewError = '请选择绑定菜单后查看实时预览';
    return;
  }
  designer.previewLoading = true;
  designer.previewError = '';
  try {
    const data = await previewPrintDesign({ menuId: form.menuId, layoutConfig: buildLayoutPayload() });
    const layout = buildLayoutPayload();
    const width = layout.orientation === 'landscape' ? '100%' : layout.paperSize === 'A5' ? '148mm' : layout.paperSize === 'LETTER' ? '216mm' : '210mm';
    designer.previewHtml =
      `<!doctype html><html><head><meta charset="utf-8"><title>预览</title><style>` +
      `body{margin:0;background:#eef0f3;padding:12px}.paper{background:#fff;width:${width};max-width:100%;margin:0 auto;box-shadow:0 1px 6px rgba(0,0,0,.12);box-sizing:border-box}@media print{body{background:#fff;padding:0}.paper{box-shadow:none;width:auto;max-width:none}}` +
      `</style></head><body><div class="paper">${data.html || ''}</div></body></html>`;
  } catch (err) {
    designer.previewError = err?.message || '预览渲染失败';
  } finally {
    designer.previewLoading = false;
  }
}
// 监听绑定菜单变化：切换时清空旧字段并加载新菜单数据源；编辑回显时避免重复请求
watch(
  () => form.menuId,
  (menuId, old) => {
    if (!modal.open || form.mode !== 'design' || menuId === old) return;
    if (!menuId) {
      resetDesigner();
      return;
    }
    if (!designer.source || designer.source.menuId !== menuId) {
      loadMenuSource(menuId);
    }
  },
);
// 监听设计器布局配置变化：防抖刷新实时预览
watch(
  () => (modal.open && form.mode === 'design' ? JSON.stringify(buildLayoutPayload()) : ''),
  () => {
    if (!modal.open || form.mode !== 'design' || !form.menuId) return;
    clearTimeout(previewTimer);
    previewTimer = setTimeout(() => renderDesignPreview(), 450);
  },
);
// 保存打印模板：按模式校验必填项，可视化模式提交绑定菜单与布局配置，HTML 模式提交内容
async function handleSave() {
  if (!form.name.trim() || !form.code.trim()) {
    message.warning('请填写模板名称和编码');
    return;
  }
  if (form.mode === 'html' && !form.content.trim()) {
    message.warning('请填写模板内容');
    return;
  }
  if (form.mode === 'design' && !form.menuId) {
    message.warning('请选择绑定菜单');
    return;
  }
  modal.saving = true;
  // 组装提交数据：HTML 模式只提交 content，可视化模式提交 menuId 与 layoutConfig
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    remark: form.remark.trim() || undefined,
    status: form.status,
    content: form.mode === 'html' ? form.content : '',
    menuId: form.mode === 'design' ? form.menuId : null,
    layoutConfig: form.mode === 'design' ? buildLayoutPayload() : null,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createPrintTemplate(payload);
      message.success('新增成功');
    } else {
      await updatePrintTemplate(modal.editingId, payload);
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
// 删除打印模板：二次确认后调用删除接口并刷新列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除打印模板「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deletePrintTemplate(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

// 打印预览状态：open 控制显隐、template 当前模板、variables 旧版模板变量对象（变量名 -> 文本值）、
// recordId 结构化记录 ID、html 渲染结果、exporting 导出 PDF 中标记。
const preview = reactive({
  open: false,
  template: null,
  variables: {},
  recordId: '',
  html: '',
  exporting: false,
});
// 预览 iframe DOM 引用，浏览器打印时通过其 contentWindow 触发打印对话框
const previewFrame = ref();
// 打印变量编辑器引用：渲染与导出 PDF 前调用 validate() 校验行级错误并通过 getValue() 取变量对象
const printVariablesRef = ref(null);
// 旧版模板常用占位符默认示例值：命中这些占位符时预填，便于直接预览效果
const printVariableDefaults = {
  title: '打印通知',
  name: '张三',
  date: '2026-12-30',
  amount: '100.00',
};
// 打开打印预览弹窗：记录当前模板并清空旧渲染结果；旧版 HTML 模板扫描模板内容中的占位符自动生成变量行，
// 随后立即渲染预览。
function openPreview(record) {
  preview.template = record;
  preview.html = '';
  preview.recordId = '';
  preview.variables = record.layoutConfig
    ? {}
    : buildVariablesFromPlaceholders(record.content || '', printVariableDefaults);
  preview.open = true;
  loadPrintableMenus();
  renderPreview();
}
// 解析旧版预览变量：校验变量编辑器行级错误并返回变量对象；校验失败时提示并返回 null。
// 弹窗刚打开时变量编辑器可能尚未挂载（ref 为空），此时回退到按占位符生成的初始变量，保证首次渲染即可预览。
function resolveLegacyVariables() {
  const editor = printVariablesRef.value;
  const variableError = editor?.validate?.();
  if (variableError) {
    message.warning(`打印变量：${variableError}`);
    return null;
  }
  return editor?.getValue?.() || preview.variables || {};
}
// 渲染打印预览：旧版使用变量键值编辑器结果调用渲染接口；结构化模板按记录 ID/前 50 条渲染
async function renderPreview() {
  if (!preview.template) return;
  let variables = {};
  let recordId = null;
  if (!preview.template.layoutConfig) {
    const resolved = resolveLegacyVariables();
    if (!resolved) return;
    variables = resolved;
  } else if (preview.recordId?.toString().trim()) {
    recordId = Number(preview.recordId);
    if (!Number.isInteger(recordId) || recordId <= 0) {
      message.warning('记录 ID 必须为正整数');
      return;
    }
  }
  try {
    // 调用后端渲染接口，旧版替换占位符，结构化模板按菜单数据源输出打印 HTML
    const data = await renderPrintTemplate({ templateId: preview.template.id, variables, recordId });
    // 拼装带 UTF-8 声明的完整 HTML 文档写入 iframe srcdoc，确保打印样式与中文正常显示
    const wrap = `<!doctype html><html><head><meta charset="utf-8"><title>${data.title || ''}</title></head><body>${data.html || ''}</body></html>`;
    preview.html = wrap;
  } catch {
    preview.html = '';
  }
}
// 浏览器打印：聚焦预览 iframe 后调用其 contentWindow.print()，按当前渲染结果弹出打印对话框
function printFrame() {
  const frame = previewFrame.value;
  if (frame?.contentWindow) {
    frame.contentWindow.focus();
    frame.contentWindow.print();
  }
}
// 导出 PDF：旧版使用变量键值编辑器结果，结构化模板校验记录 ID 后调用后端 PDF 渲染接口，下载返回的文件流
async function exportPdf() {
  if (!preview.template) return;
  let variables = {};
  let recordId = null;
  if (!preview.template.layoutConfig) {
    const resolved = resolveLegacyVariables();
    if (!resolved) return;
    variables = resolved;
  } else if (preview.recordId?.toString().trim()) {
    recordId = Number(preview.recordId);
    if (!Number.isInteger(recordId) || recordId <= 0) {
      message.warning('记录 ID 必须为正整数');
      return;
    }
  }
  // 变量校验通过后进入导出中状态，防止重复生成 PDF
  preview.exporting = true;
  try {
    // 请求后端按模板与变量/记录 ID 渲染 PDF，返回二进制 Blob
    const blob = await renderPrintPdf({ templateId: preview.template.id, variables, recordId });
    // 通过临时对象 URL 自动下载 PDF，文件名使用模板编码加时间戳，随后释放对象 URL
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `${preview.template.code}_${Date.now()}.pdf`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
    message.success('PDF 已生成');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    preview.exporting = false;
  }
}

// 页面挂载后加载第一页打印模板与可绑定菜单清单
onMounted(() => {
  loadData();
  loadPrintableMenus();
});
</script>

<style scoped>
/* 旧版 HTML 模板变量区：位于预览工具栏上方，与打印结果保持适当间距 */
.preview-variables {
  margin-bottom: 12px;
  padding: 10px 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
/* 变量区说明文字：浅色小字说明变量来源 */
.preview-variables-tip {
  margin-bottom: 8px;
  font-size: 12px;
  line-height: 1.5;
  color: var(--lx-text-secondary, #8c8c8c);
}
.print-frame {
  width: 100%;
  height: 460px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: #fff;
  margin-top: 12px;
}
/* 可视化设计器：左侧字段面板、中间布局配置、右侧实时预览三栏布局 */
.designer {
  display: flex;
  flex-direction: column;
  gap: 10px;
  margin-bottom: 12px;
}
.designer-head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
  padding: 10px 12px;
  background: var(--lx-canvas-bg, #fafafa);
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
}
.designer-head-item {
  display: flex;
  align-items: center;
  gap: 8px;
}
.designer-head-actions {
  margin-left: auto;
}
.designer-source {
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.55));
}
.designer-label {
  margin-bottom: 4px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
}
.designer-body {
  display: grid;
  grid-template-columns: 240px minmax(0, 1fr) 340px;
  gap: 10px;
  align-items: start;
}
.designer-panel {
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  padding: 10px;
  background: #fff;
  min-width: 0;
}
.designer-panel-title {
  font-size: 13px;
  font-weight: 600;
  margin-bottom: 8px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
.designer-tip {
  font-size: 11px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.designer-empty {
  padding: 16px 10px;
  text-align: center;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 6px;
}
.designer-empty.small {
  padding: 8px;
}
.designer-source-binding {
  margin-left: 6px;
}
.field-list {
  max-height: 520px;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 10px;
}
/* 字段面板按主表/表体绑定分组，表体字段使用“绑定名称.字段名”组合键 */
.field-group {
  display: flex;
  flex-direction: column;
  gap: 5px;
}
.field-group-head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px;
  padding-bottom: 4px;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
  font-size: 12px;
}
.field-group-name {
  font-weight: 600;
}
.field-group-source {
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.designer-table-source {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  margin-bottom: 8px;
}
.designer-table-source .designer-label {
  margin-bottom: 0;
}
.field-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 4px;
  padding: 6px 8px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  cursor: grab;
  background: var(--lx-canvas-bg, #fafafa);
}
.field-item-main {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.field-name {
  font-size: 12px;
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.field-comment {
  font-size: 11px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.field-item-actions {
  display: flex;
  flex-shrink: 0;
}
.config-panel {
  max-height: 620px;
  overflow-y: auto;
}
.designer-switches {
  display: flex;
  gap: 18px;
  margin: 10px 0;
  font-size: 12px;
}
.designer-section-head {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 8px;
  margin: 8px 0 6px;
}
.designer-section-head .designer-panel-title {
  margin-bottom: 0;
}
.drop-zone {
  min-height: 42px;
  padding: 6px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 6px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.config-row {
  display: grid;
  gap: 6px;
  align-items: center;
}
.info-row {
  grid-template-columns: 110px minmax(0, 1fr) 28px 28px 42px;
}
.table-row {
  grid-template-columns: 90px minmax(0, 1fr) 64px 86px 88px;
}
.config-field {
  font-size: 12px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.col-head {
  font-size: 11px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.row-actions {
  display: flex;
  justify-content: flex-end;
}
.preview-panel {
  height: 620px;
  display: flex;
  flex-direction: column;
}
.designer-preview-frame {
  flex: 1;
  width: 100%;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: #eef0f3;
}
/* 手机端打印模板设计器：字段/配置/预览三栏纵向堆叠并限制高度，避免弹窗内横向溢出 */
@media (max-width: 768px) {
  .designer-body {
    grid-template-columns: minmax(0, 1fr);
  }
  .designer-head {
    align-items: stretch;
  }
  .designer-head-item {
    width: 100%;
    flex-wrap: wrap;
  }
  /* 绑定菜单下拉与明细数据源下拉在桌面端为固定宽度，手机端改为铺满避免撑出弹窗 */
  .designer-head-item :deep(.ant-select),
  .designer-table-source :deep(.ant-select) {
    width: 100% !important;
    min-width: 0;
  }
  .designer-table-source {
    align-items: stretch;
  }
  .designer-head-actions {
    margin-left: 0;
    width: 100%;
  }
  .field-list {
    max-height: 220px;
  }
  .preview-panel {
    height: auto;
  }
  .designer-preview-frame {
    flex: none;
    height: 320px;
    min-height: 260px;
  }
  .print-frame {
    height: 360px;
  }
}
</style>
