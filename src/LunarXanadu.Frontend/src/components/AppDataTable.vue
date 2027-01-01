<!--
  文件说明：src/LunarXanadu.Frontend/src/components/AppDataTable.vue
  模块职责：全局通用数据表格组件，以 vxe-grid 为内核统一承载业务页面的列表、分页、树表、行选中与表格工具栏。
  主要功能：
  - 兼容原 Ant Design Vue a-table 的 columns/dataSource/bodyCell/pagination 使用方式，降低各业务页面迁移成本；
  - 启用 vxe-grid 自带工具栏的刷新、导入、导出（CSV/XLSX/HTML/XML/TXT）、打印、放大还原与列设置能力；
  - 打印面板增加“使用打印模板”选项：可加载绑定当前菜单的启用打印模板并按模板效果打印，不选择模板时保持 vxe 默认表格打印；
  - 将 Ant 风格的 bodyCell 插槽适配为 vxe 列默认插槽，未命中自定义渲染时回退展示原始字段值；
  - 支持后端分页透传 change 事件与纯前端本地分页（无 total 的内联分页对象）自动切片；
  - 支持树形表格的展开行键映射、自定义行点击及行样式；
  - 业务数据列默认启用自适应列宽：页面列定义的固定宽度转为 vxe minWidth（最小可读宽度）参与容器宽度分配，
    宽屏时自动铺满容器，窄屏或列过多时保持最小宽度并在表格内部横向滚动；操作列保持固定紧凑宽度。
  数据流：业务页面传入响应式 columns 与 dataSource，本组件转换为 vxe-grid 配置并渲染；
          分页变化时抛出 change({ current, pageSize }) 由页面更新查询条件并重新请求接口。
-->
<template>
  <!-- 根容器承接 data-testid 等透传属性，保证 E2E 通过 tbody tr 仍可定位到内部 vxe 表格行 -->
  <div class="app-data-table" v-bind="$attrs">
    <vxe-grid
      ref="gridRef"
      :columns="vxeColumns"
      :data="displayRows"
      :loading="loading"
      :size="vxeSize"
      :row-config="vxeRowConfig"
      :tree-config="vxeTreeConfig"
      :pager-config="vxePagerConfig"
      :toolbar-config="toolbarConfig"
      :zoom-config="zoomConfig"
      :import-config="importConfig"
      :export-config="exportConfig"
      :print-config="printConfig"
      :row-class-name="resolvedRowClassName"
      :row-style="resolvedRowStyle"
      :empty-text="emptyText"
      :show-header-overflow="true"
      :auto-resize="true"
      @page-change="handlePageChange"
      @cell-click="handleCellClick"
      @toggle-tree-expand="handleTreeExpandChange"
    />
  </div>
</template>

<script setup>
/**
 * 脚本逻辑分区：
 * 1. 接收业务页面原始表格属性并声明可触发事件；
 * 2. 将 Ant 列定义转换为 vxe 列配置，在列默认插槽内桥接页面的 bodyCell 插槽；
 * 3. 组装工具栏、分页、树表、导入导出、放大及行交互配置；
 * 4. 处理分页变化与树节点展开事件，向业务页面回传兼容旧逻辑的数据结构。
 */
import { Comment, Fragment, Text, computed, getCurrentInstance, h, nextTick, ref, useSlots, watch } from 'vue';
import { useRoute } from 'vue-router';
import dayjs from 'dayjs';
import { Select as ASelect } from 'ant-design-vue';
import { getPrintTemplatesByMenu, renderPrintTemplateByMenu } from '../api/ecosystem';
import { useIsMobile } from '../composables/useResponsive';

// 组件属性：保留 a-table 原有属性名，页面迁移时只需替换标签名即可继续工作
const props = defineProps({
  // 表格列定义，沿用 Ant 结构（title/dataIndex/key/width/fixed/ellipsis/align）
  columns: {
    type: Array,
    default: () => [],
  },
  // 表格数据集合，后端分页时为当前页数据，本地分页时为完整数据集
  dataSource: {
    type: Array,
    default: () => [],
  },
  // 表格加载状态，透传给 vxe-grid 显示加载遮罩
  loading: {
    type: Boolean,
    default: false,
  },
  // 分页配置：false 关闭分页；响应式对象含 total 时走后端分页；无 total 的内联对象走本地分页
  pagination: {
    type: [Object, Boolean],
    default: false,
  },
  // 行主键字段名，用作 vxe row-config.keyField 以及树表节点标识
  rowKey: {
    type: String,
    default: 'id',
  },
  // 表格尺寸，Ant 的 small 映射为 vxe 的 small，其余使用 medium
  size: {
    type: String,
    default: 'medium',
  },
  // 兼容 Ant 的 scroll 属性（当前由 vxe 按列宽自动横向滚动，无需额外传递）
  scroll: {
    type: Object,
    default: undefined,
  },
  // 自定义行交互：Ant 风格函数，返回 { onClick, style } 等对象
  customRow: {
    type: Function,
    default: undefined,
  },
  // 自定义行类名：字符串或 (record) => string，用于选中行高亮
  rowClassName: {
    type: [String, Function],
    default: '',
  },
  // 树形表格展开的行键集合；传入该属性即启用 vxe 树形表格模式
  expandedRowKeys: {
    type: Array,
    default: undefined,
  },
  // Ant 空状态配置，仅使用 emptyText 作为 vxe 空数据文案
  locale: {
    type: Object,
    default: undefined,
  },
  // 导出文件名前缀，未传时使用当前路由标题
  exportName: {
    type: String,
    default: '',
  },
  // 是否显示 vxe 表格工具栏：弹窗内选择表/字段等辅助表格可关闭工具栏，避免导入导出等按钮干扰选择操作
  showToolbar: {
    type: Boolean,
    default: true,
  },
  // 是否启用业务列自适应宽度（默认开启）：关闭后恢复按页面列定义固定宽度渲染；
  // 单个列也可通过列定义上的 fixedWidth: true 保留固定宽度，不参与自适应分配。
  adaptiveColumns: {
    type: Boolean,
    default: true,
  },
});

// 组件事件：change 兼容 a-table 分页参数，refresh 供页面重新请求数据，expanded-rows-change 同步树表展开结果
const emit = defineEmits(['change', 'refresh', 'expanded-rows-change']);

// 读取父级作用域下的 bodyCell 插槽与当前路由标题（用于默认导出文件名）
const slots = useSlots();
const route = useRoute();
// 是否手机视口（≤768px）：手机端精简分页布局并允许工具栏与分页控件换行，桌面端保持完整工具栏与分页。
const isMobile = useIsMobile();
// 当前组件实例：用于判断业务页面是否传入 @refresh 监听，未传入时刷新按钮降级为重新载入当前数据源
const instance = getCurrentInstance();

// vxe-grid 实例引用：用于树节点展开后读取展开记录，计算同步给页面的展开键
const gridRef = ref(null);

// 当前页面菜单主键：动态路由 meta.menuId 记录菜单 ID，打印弹窗据此加载绑定当前菜单的打印模板
const currentPrintMenuId = computed(() => Number(route.meta?.menuId) || 0);
// 当前菜单可用的启用打印模板摘要列表（id/name/code/menuId）
const printTemplates = ref([]);
// 打印模板列表加载中标记：驱动打印弹窗内模板下拉框 loading
const printTemplatesLoading = ref(false);
// 打印弹窗当前选择的模板主键；未选择时使用 vxe 默认表格打印
const printTemplateId = ref(undefined);
// 已选模板渲染结果：记录 templateId 与渲染 HTML，防止切换模板后误打印旧结果
const renderedPrintTemplate = ref(null);
// 打印模板渲染中标记
const printTemplateRendering = ref(false);
// 打印模板加载或渲染失败提示
const printTemplateError = ref('');
// 模板加载请求序号：路由切换时丢弃过期响应，避免旧菜单模板覆盖当前菜单
let printTemplateLoadSeq = 0;
// 模板渲染请求序号：快速切换模板时丢弃过期渲染结果
let printTemplateRenderSeq = 0;

/**
 * 加载指定菜单已绑定的启用打印模板列表，并清空上次选择的模板与渲染结果。
 * @param {number} menuId 当前页面菜单主键
 */
async function loadPrintTemplates(menuId) {
  const seq = ++printTemplateLoadSeq;
  printTemplateId.value = undefined;
  renderedPrintTemplate.value = null;
  printTemplateError.value = '';
  printTemplateRendering.value = false;
  printTemplateRenderSeq += 1;
  if (!menuId) {
    printTemplates.value = [];
    printTemplatesLoading.value = false;
    return;
  }

  printTemplatesLoading.value = true;
  try {
    const list = await getPrintTemplatesByMenu(menuId);
    if (seq === printTemplateLoadSeq) {
      printTemplates.value = Array.isArray(list) ? list : [];
    }
  } catch {
    if (seq === printTemplateLoadSeq) {
      printTemplates.value = [];
    }
  } finally {
    if (seq === printTemplateLoadSeq) {
      printTemplatesLoading.value = false;
    }
  }
}

// 当前页面菜单变化时重新加载绑定模板；仅显示工具栏的表格需要打印模板，辅助选择表格跳过请求
watch(
  [currentPrintMenuId, () => props.showToolbar],
  ([menuId, showToolbar]) => {
    if (!showToolbar) {
      printTemplates.value = [];
      printTemplateId.value = undefined;
      renderedPrintTemplate.value = null;
      printTemplateError.value = '';
      return;
    }
    loadPrintTemplates(menuId);
  },
  { immediate: true },
);

// 打印模板下拉选项：展示模板名称与编码，未选择时按默认表格打印
const printTemplateOptions = computed(() =>
  printTemplates.value.map((item) => ({
    value: item.id,
    label: `${item.name}（${item.code}）`,
  })),
);
// 当前选中的打印模板摘要，用于打印文档标题与状态提示
const selectedPrintTemplate = computed(
  () => printTemplates.value.find((item) => item.id === printTemplateId.value) || null,
);

/**
 * 选择或清空打印模板：选择模板时立即请求后端按当前菜单渲染模板 HTML，供打印确认时同步输出；
 * 清空模板时清空渲染结果并恢复 vxe 默认表格打印。
 * @param {number|undefined} value 模板主键，清空时为 undefined
 */
async function handlePrintTemplateChange(value) {
  printTemplateId.value = value ?? undefined;
  const seq = ++printTemplateRenderSeq;
  renderedPrintTemplate.value = null;
  printTemplateError.value = '';
  if (!value) {
    printTemplateRendering.value = false;
    return;
  }

  const menuId = currentPrintMenuId.value;
  if (!menuId) {
    printTemplateError.value = '未识别当前菜单，无法使用打印模板';
    printTemplateRendering.value = false;
    return;
  }

  printTemplateRendering.value = true;
  try {
    const data = await renderPrintTemplateByMenu(menuId, { templateId: value, variables: {} });
    if (seq !== printTemplateRenderSeq) return;
    renderedPrintTemplate.value = {
      templateId: value,
      html: data?.html || '',
      title: data?.title || selectedPrintTemplate.value?.name || '',
    };
    if (!data?.html) {
      printTemplateError.value = '打印模板渲染结果为空';
    }
  } catch (error) {
    if (seq !== printTemplateRenderSeq) return;
    renderedPrintTemplate.value = null;
    printTemplateError.value = error?.message || '打印模板渲染失败';
  } finally {
    if (seq === printTemplateRenderSeq) {
      printTemplateRendering.value = false;
    }
  }
}

/**
 * 渲染 vxe 打印弹窗顶部的“使用打印模板”选择区：模板列表仅包含绑定当前菜单的启用模板，
 * 提供加载中、渲染中、失败提示与默认打印说明，选择后由 printMethod 使用模板 HTML 输出。
 * @returns {import('vue').VNode} 打印弹窗顶部选项 VNode
 */
function renderPrintTemplateSelector() {
  const options = printTemplateOptions.value;
  const selectDisabled = printTemplatesLoading.value || options.length === 0;
  const statusText = printTemplateRendering.value
    ? '模板渲染中，请稍候...'
    : printTemplateError.value
      ? printTemplateError.value
      : selectedPrintTemplate.value
        ? '将按所选打印模板效果打印'
        : '不选择时按默认表格样式打印';
  return h(
    'div',
    {
      class: 'app-data-table-print-template',
      style:
        'display:flex;align-items:center;gap:12px;flex-wrap:wrap;padding:0 0 12px;margin-bottom:12px;border-bottom:1px solid #f0f0f0;',
    },
    [
      h('span', { style: 'font-weight:500;color:rgba(0,0,0,0.88);' }, '使用打印模板'),
      h(ASelect, {
        value: printTemplateId.value,
        options,
        allowClear: true,
        showSearch: true,
        optionFilterProp: 'label',
        loading: printTemplatesLoading.value,
        disabled: selectDisabled,
        placeholder: printTemplatesLoading.value
          ? '正在加载当前菜单打印模板...'
          : options.length
            ? '不使用模板（默认表格打印）'
            : '当前菜单暂无绑定打印模板',
        style: 'width: 320px;',
        'data-testid': 'table-print-template-select',
        'onUpdate:value': handlePrintTemplateChange,
      }),
      h(
        'span',
        {
          style: `font-size:12px;color:${printTemplateError.value ? '#ff4d4f' : 'rgba(0,0,0,0.45)'};`,
        },
        statusText,
      ),
    ],
  );
}

// 本地分页组件内部维护的当前页码，仅在分页对象没有 total 时生效
const localCurrentPage = ref(1);

// 识别操作列：操作按钮列不绑定导出字段，避免把按钮文本写入导出结果
const ACTION_COLUMN_KEYS = ['actions', 'action', 'operate'];
// 手机端操作列统一收敛宽度：桌面端多按钮操作列常为 200~320px，手机端压缩至 108px 并让按钮紧凑换行，
// 避免固定右侧操作列占据大半屏幕、挤压数据列的可见区域。
const MOBILE_ACTION_COLUMN_WIDTH = 108;
// 桌面端操作列缺少显式 width 时的兜底固定宽度，避免操作按钮列误参与自适应分配而被拉宽或挤压。
const DEFAULT_ACTION_COLUMN_WIDTH = 140;
// 普通业务列既未声明 width 也未声明 minWidth 时的默认最小宽度：保证窄屏下每列仍有可读空间，
// 列数较少且容器充足时由 vxe 按各列 minWidth 比例分配剩余宽度自动铺满。
const DEFAULT_COLUMN_MIN_WIDTH = 100;

/**
 * 解析业务列参与自适应分配的最小宽度：显式 minWidth 优先，其次复用页面原固定 width 作为最小可读宽度，
 * 都未提供时回退默认最小宽度。vxe 会按各列 minWidth 比例分配容器剩余空间，容器不足时保持最小宽度并横向滚动。
 * @param {object} column 业务页面传入的 Ant 风格列定义
 * @returns {number|string} 传给 vxe 的 minWidth 值
 */
function resolveAdaptiveMinWidth(column) {
  const explicitMinWidth = column?.minWidth;
  if (typeof explicitMinWidth === 'number' && Number.isFinite(explicitMinWidth) && explicitMinWidth > 0) {
    return explicitMinWidth;
  }
  if (typeof explicitMinWidth === 'string' && explicitMinWidth.trim() !== '') {
    return explicitMinWidth;
  }
  const width = column?.width;
  if (typeof width === 'number' && Number.isFinite(width) && width > 0) {
    return width;
  }
  if (typeof width === 'string' && width.trim() !== '') {
    // vxe 支持百分比字符串与 'auto' 等最小宽度写法，原样透传；纯数字字符串转数值，避免出现无意义字符串宽度
    const numericWidth = Number(width);
    return Number.isFinite(numericWidth) && numericWidth > 0 ? numericWidth : width;
  }
  return DEFAULT_COLUMN_MIN_WIDTH;
}

/**
 * 判断列定义是否为按钮操作列：actions/operate 一律视为操作列；
 * action 仅在未绑定 dataIndex 时视为操作列，避免把操作日志页的“操作内容”文本列误压缩。
 * @param {object} column 列定义
 * @returns {boolean} 是否为按钮操作列
 */
function isActionColumnDef(column) {
  const key = String(column?.key || column?.dataIndex || '');
  if (!ACTION_COLUMN_KEYS.includes(key)) return false;
  return !(key === 'action' && column?.dataIndex);
}

// 是否树形模式：只要页面传入 expandedRowKeys（菜单、机构树表）即启用
const isTree = computed(() => Array.isArray(props.expandedRowKeys));

// 是否为本地分页：内联分页对象没有 total，说明数据已在页面一次性加载，由本组件切片展示
const isLocalPagination = computed(() => {
  return Boolean(props.pagination) && typeof props.pagination === 'object' && typeof props.pagination.total !== 'number';
});

// 从对象中按 dataIndex（支持点路径）读取原始字段值，用于 bodyCell 未匹配时的默认展示
function readFieldValue(record, dataIndex) {
  if (!record || dataIndex === undefined || dataIndex === null) return '';
  if (typeof dataIndex === 'string' && dataIndex.includes('.')) {
    return dataIndex.split('.').reduce((value, key) => (value == null ? undefined : value[key]), record);
  }
  return record[dataIndex];
}

// 递归判断插槽返回值是否包含真正可渲染内容，用于过滤 v-if 分支未命中产生的注释/空文本节点
function hasRenderableContent(nodes) {
  if (nodes === null || nodes === undefined) return false;
  if (Array.isArray(nodes)) {
    return nodes.some((node) => hasRenderableContent(node));
  }
  if (typeof nodes === 'string' || typeof nodes === 'number') {
    return String(nodes).trim() !== '';
  }
  if (typeof nodes !== 'object') return true;
  if (nodes.type === Comment) return false;
  if (nodes.type === Text) return String(nodes.children || '').trim() !== '';
  if (nodes.type === Fragment) return hasRenderableContent(nodes.children);
  return true;
}

// 渲染单元格：优先调用页面原有 bodyCell 插槽；若该列没有任何自定义内容则回退显示字段原始值。
// 操作列统一包裹 lx-action-cell 容器，供手机端样式收紧按钮间距并允许自动换行；桌面端不改变视觉。
function renderBodyCell(antColumn, record) {
  let content;
  const parentSlot = slots.bodyCell;
  if (parentSlot) {
    const rendered = parentSlot({ column: antColumn, record });
    if (hasRenderableContent(rendered)) {
      content = rendered;
    }
  }
  if (content === undefined) {
    const value = readFieldValue(record, antColumn.dataIndex);
    content = value === null || value === undefined ? '' : value === '' ? '' : String(value);
  }
  if (isActionColumnDef(antColumn)) {
    return h('div', { class: 'lx-action-cell' }, [content]);
  }
  return content;
}

// 将 Ant 列定义转换为 vxe-grid 列配置，并为每列绑定统一的单元格渲染器
const vxeColumns = computed(() => {
  return props.columns.map((column, index) => {
    const key = column.key || (typeof column.dataIndex === 'string' ? column.dataIndex : `col_${index}`);
    const antColumn = { ...column, key };
    // 操作列不设置 field，vxe 默认导出逻辑会自动排除无字段列；其他列保留字段用于导出
    const isActionColumn = ACTION_COLUMN_KEYS.includes(String(key));
    const field = typeof column.dataIndex === 'string' ? column.dataIndex : isActionColumn ? undefined : column.key;
    const actionColumn = isActionColumnDef(column);
    // 列宽策略分三类：
    // 1. 操作列始终保持固定宽度（手机端上限 108px，桌面端沿用页面原宽度），不参与自适应分配，避免按钮列被拉宽或挤压；
    // 2. 显式声明 fixedWidth: true 或表格关闭 adaptiveColumns 时保留原始固定宽度；
    // 3. 其余业务列默认自适应：只传 minWidth（原 width 转作最小可读宽度），由 vxe 按容器宽度分配列宽。
    let resolvedWidth;
    let resolvedMinWidth;
    if (actionColumn) {
      const hasMobileWidthLimit = typeof column.width === 'number' && column.width > 0 && column.width <= MOBILE_ACTION_COLUMN_WIDTH;
      resolvedWidth = isMobile.value
        ? hasMobileWidthLimit
          ? column.width
          : MOBILE_ACTION_COLUMN_WIDTH
        : column.width ?? DEFAULT_ACTION_COLUMN_WIDTH;
      resolvedMinWidth = undefined;
    } else if (!props.adaptiveColumns || column.fixedWidth === true) {
      resolvedWidth = column.width;
      resolvedMinWidth = column.minWidth;
    } else {
      resolvedWidth = undefined;
      resolvedMinWidth = resolveAdaptiveMinWidth(column);
    }
    const vxeColumn = {
      field,
      title: column.title,
      width: resolvedWidth,
      minWidth: resolvedMinWidth,
      align: column.align,
      fixed: column.fixed === true ? 'left' : column.fixed,
      // 省略列使用 vxe tooltip 模式，鼠标悬停可查看被截断字段/注释全文
      showOverflow: column.ellipsis ? 'tooltip' : undefined,
      // 列默认插槽使用函数形式，vxe 渲染时调用 renderBodyCell 完成插槽桥接与默认值回退
      slots: {
        default: ({ row }) => renderBodyCell(antColumn, row),
      },
    };
    // 树形表格把展开图标放在首列，和原 Ant 树表展示位置保持一致
    if (isTree.value && index === 0) {
      vxeColumn.treeNode = true;
    }
    return vxeColumn;
  });
});

// 本地分页时截取当前页数据；后端分页直接展示接口返回的当前页数据
const displayRows = computed(() => {
  if (!isLocalPagination.value) return props.dataSource || [];
  const pageSize = Number(props.pagination.pageSize) || 10;
  const maxPage = Math.max(1, Math.ceil((props.dataSource?.length || 0) / pageSize));
  const current = Math.min(Math.max(1, localCurrentPage.value), maxPage);
  const start = (current - 1) * pageSize;
  return (props.dataSource || []).slice(start, start + pageSize);
});

// 表格尺寸映射：兼容 Ant 的 small 与默认尺寸
const vxeSize = computed(() => (props.size === 'small' ? 'small' : 'medium'));

// 行配置：指定唯一主键字段，保证树表展开、导出与内部行标识稳定
const vxeRowConfig = computed(() => ({
  keyField: props.rowKey || 'id',
  isHover: true,
}));

// 树表配置：传入展开行键集合即可在首次加载时展开对应节点，后续展开/收起由 vxe 内部维护
const vxeTreeConfig = computed(() => {
  if (!isTree.value) return undefined;
  return {
    childrenField: 'children',
    expandRowKeys: props.expandedRowKeys || [],
    showIcon: true,
  };
});

// 分页配置：兼容响应式后端分页对象与内联本地分页对象
const vxePagerConfig = computed(() => {
  const pager = props.pagination;
  if (!pager || typeof pager !== 'object') {
    return { enabled: false };
  }
  const localMode = isLocalPagination.value;
  const pageSize = Number(pager.pageSize) || 10;
  const total = localMode ? (props.dataSource?.length || 0) : Number(pager.total) || 0;
  // 本地分页当前页限制在有效页码范围内，避免数据量减少后页码越界显示空页
  const maxLocalPage = Math.max(1, Math.ceil(total / pageSize));
  const currentPage = localMode
    ? Math.min(Math.max(1, localCurrentPage.value), maxLocalPage)
    : Number(pager.current) || 1;
  // 页码工具条布局：桌面端展示总数、上下页与页码跳转；手机端仅保留上一页/页码/下一页，避免分页控件溢出屏幕
  const layouts = isMobile.value
    ? ['PrevPage', 'Number', 'NextPage']
    : ['Total', 'PrevJump', 'PrevPage', 'Number', 'NextPage', 'NextJump'];
  // 原 a-table 传入 showSizeChanger/showQuickJumper 时桌面端保留对应交互能力；手机端不追加，减少占宽
  if (!isMobile.value && !localMode && pager.showSizeChanger) {
    layouts.push('Sizes');
  }
  if (!isMobile.value && !localMode && pager.showQuickJumper) {
    layouts.push('Jump');
  }
  return {
    enabled: true,
    currentPage,
    pageSize,
    total,
    pageSizes: [10, 20, 50, 100],
    pagerCount: isMobile.value ? 5 : 7,
    layouts,
  };
});

// 导出/打印文件名：优先使用页面传入的名称，其次使用路由标题，并移除文件名非法字符
const exportBaseName = computed(() => {
  const rawName = props.exportName || route.meta?.title || '表格数据';
  return String(rawName).replace(/[\\/:*?"<>|]/g, '').trim() || '表格数据';
});

// 工具栏配置：启用 vxe 内置刷新、导入、导出、打印、放大还原与列设置
const toolbarConfig = computed(() => ({
  enabled: props.showToolbar,
  size: 'small',
  // 刷新按钮优先触发页面 @refresh 重新请求后端；模态框内静态表格未监听事件时用当前数据源重载表格
  refresh: {
    queryMethod: () => {
      if (instance?.vnode.props?.onRefresh) {
        emit('refresh');
        return;
      }
      return gridRef.value?.reloadData?.(props.dataSource || []);
    },
  },
  // 树表不支持 vxe 原生行导入，树形表格隐藏导入按钮避免误导用户；其他表格全部开启
  import: !isTree.value,
  export: true,
  print: true,
  zoom: true,
  custom: true,
  // 工具栏左侧自定义按钮插槽：承载各业务页面迁移过来的新增、导入、导出等页面级操作按钮；
  // Vue 对带连字符的插槽名保留 #toolbar-buttons 原键名，同时兼容驼峰访问方式
  slots: {
    buttons: () => {
      const toolbarButtonsSlot = slots['toolbar-buttons'] || slots.toolbarButtons;
      return toolbarButtonsSlot ? toolbarButtonsSlot() : [];
    },
  },
}));

// 放大配置：允许按 Esc 退出全屏放大，与 vxe-grid 内置 zoom 能力配合
const zoomConfig = { escRestore: true };

// 导入配置：开启 vxe 支持的 CSV/XLSX/HTML/XML/TXT 类型，默认覆盖当前表格展示行
const importConfig = {
  enabled: true,
  types: ['csv', 'xlsx', 'html', 'xml', 'txt'],
  mode: 'covering',
  modes: ['covering', 'insertTop'],
};

// 导出配置：导出文件名按路由标题加时间戳生成，支持当前页与全部数据模式
const exportConfig = computed(() => ({
  enabled: true,
  types: ['csv', 'xlsx', 'html', 'xml', 'txt'],
  filename: () => `${exportBaseName.value}_${dayjs().format('YYYYMMDDHHmmss')}`,
  sheetName: exportBaseName.value,
}));

// 打印配置：保留 vxe 默认打印面板与字段/数据/列宽选项，在面板顶部增加“使用打印模板”选择区；
// 选择模板且渲染完成时由 printMethod 返回模板渲染 HTML，否则原样返回 vxe 默认表格 HTML 走组件默认打印
const printConfig = computed(() => ({
  enabled: true,
  sheetName: () => selectedPrintTemplate.value?.name || exportBaseName.value,
  slots: {
    top: () => renderPrintTemplateSelector(),
  },
  printMethod: ({ html }) => {
    if (!printTemplateId.value) {
      return html;
    }
    const rendered = renderedPrintTemplate.value;
    if (rendered && rendered.templateId === printTemplateId.value && rendered.html) {
      return rendered.html;
    }
    // 模板尚在渲染或渲染失败时阻止输出错误的默认表格，提示重新等待或取消选择模板
    const tip = printTemplateError.value || '打印模板正在渲染，请稍后重新点击打印或取消选择模板';
    return `<div style="padding:32px;text-align:center;font-family:'Microsoft YaHei',sans-serif;color:#ff4d4f;">${tip}</div>`;
  },
}));

// 空数据提示文案：优先使用页面 locale.emptyText，否则使用默认中文提示
const emptyText = computed(() => props.locale?.emptyText || '暂无数据');

// 解析自定义行配置，兼容自定义行函数为空的场景
function resolveCustomRow(record) {
  if (typeof props.customRow !== 'function') return null;
  return props.customRow(record) || null;
}

// 合并页面行类名与自定义行样式，供 vxe-grid 渲染行节点时调用
function resolvedRowClassName({ row }) {
  const baseName = typeof props.rowClassName === 'function' ? props.rowClassName(row) : props.rowClassName;
  const customConf = resolveCustomRow(row);
  return [baseName, customConf?.className].filter(Boolean).join(' ');
}

// 自定义行样式：从 Ant 风格 customRow 返回对象的 style 中读取，例如选中态鼠标手型
function resolvedRowStyle({ row }) {
  const customConf = resolveCustomRow(row);
  return customConf?.style || {};
}

// 单元格点击：转发给 customRow 的 onClick，保留字典类型、代码生成表列表的行点击选择逻辑
function handleCellClick(params) {
  const customConf = resolveCustomRow(params.row);
  if (customConf?.onClick) {
    customConf.onClick(params.event || params.$event);
  }
}

// 分页变化：本地分页只更新内部页码，后端分页按原 a-table 结构抛出 change({ current, pageSize })
function handlePageChange(params) {
  const current = params.currentPage;
  const pageSize = params.pageSize;
  if (isLocalPagination.value) {
    localCurrentPage.value = current;
    return;
  }
  emit('change', { current, pageSize });
}

// 树节点展开/收起后收集当前展开记录，回传展开键集合给页面同步 expandedKeys 状态
function handleTreeExpandChange() {
  if (!isTree.value) return;
  nextTick(() => {
    const grid = gridRef.value;
    if (!grid || typeof grid.getTreeExpandRecords !== 'function') return;
    const records = grid.getTreeExpandRecords() || [];
    const keyField = props.rowKey || 'id';
    emit(
      'expanded-rows-change',
      records.map((record) => record[keyField]),
    );
  });
}
</script>

<style scoped>
/* 表格根容器占满卡片宽度，保证 vxe-grid 横向滚动与列宽自适应正常计算 */
.app-data-table {
  width: 100%;
}

/* 工具栏与表格之间保留轻量间距，并让内置工具按钮继承主题蓝色视觉 */
.app-data-table :deep(.vxe-grid--toolbar-wrapper) {
  margin-bottom: 8px;
}

/* 工具栏整体留出呼吸感与左右分组间隔，避免页面操作按钮与右侧内置工具图标挤在一起 */
.app-data-table :deep(.vxe-toolbar) {
  min-height: 36px;
  padding: 4px 0;
  gap: 16px;
}

/* 工具栏左侧业务操作按钮组：vxe 会把按钮插槽内容包在 .vxe-button--item-wrapper 内，间距必须作用在该实际容器 */
.app-data-table :deep(.vxe-toolbar .vxe-buttons--wrapper) {
  display: flex;
  align-items: center;
}

/* 左侧自定义按钮（导出、导入、新增等）之间保留 12px 间距，视觉上更舒展并与右侧图标垂直居中 */
.app-data-table :deep(.vxe-toolbar .vxe-button--item-wrapper) {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  align-items: center;
}

/* 覆盖原 Ant 选中行样式：使用半透明主题色适配亮暗模式，避免暗色模式下出现亮白色块 */
.app-data-table :deep(.vxe-body--row.selected-row > td) {
  background: rgba(22, 119, 255, 0.18) !important;
}
/* 操作列单元格包裹层在桌面端透明占位，保持与原直接子元素完全一致的布局，避免按钮意外换行或列宽变化 */
.app-data-table :deep(.lx-action-cell) {
  display: contents;
}
/* 手机端表格适配：工具栏与分页控件允许换行，表格横向滚动保持在组件内部而不撑破页面宽度 */
@media (max-width: 768px) {
  .app-data-table {
    max-width: 100%;
    overflow: hidden;
  }
  .app-data-table :deep(.vxe-grid) {
    max-width: 100%;
  }
  .app-data-table :deep(.vxe-toolbar) {
    height: auto;
    min-height: 36px;
    padding: 4px 0;
    flex-wrap: wrap;
    row-gap: 6px;
    gap: 6px;
  }
  .app-data-table :deep(.vxe-toolbar .vxe-buttons--wrapper),
  .app-data-table :deep(.vxe-toolbar .vxe-tools--wrapper),
  .app-data-table :deep(.vxe-toolbar .vxe-tools--operate),
  .app-data-table :deep(.vxe-toolbar .vxe-button--item-wrapper) {
    flex-wrap: wrap;
    row-gap: 6px;
    gap: 6px;
    max-width: 100%;
  }
  .app-data-table :deep(.vxe-toolbar .vxe-button--item-wrapper) {
    gap: 6px;
  }
  .app-data-table :deep(.vxe-pager) {
    flex-wrap: wrap;
    row-gap: 6px;
    padding: 8px 4px;
  }
  .app-data-table :deep(.vxe-table) {
    font-size: 13px;
  }
  /* 手机端操作列：收紧单元格左右内边距，按钮使用紧凑字号与间距并自动换行，只读标签允许换行避免撑宽 */
  .app-data-table :deep(.vxe-body--column .vxe-cell),
  .app-data-table :deep(.vxe-header--column .vxe-cell) {
    padding-left: 6px;
    padding-right: 6px;
  }
  .app-data-table :deep(.lx-action-cell) {
    display: block;
    max-width: 100%;
    white-space: normal;
    line-height: 20px;
  }
  .app-data-table :deep(.lx-action-cell .table-actions) {
    display: flex;
    flex-wrap: wrap;
    gap: 0 2px;
  }
  .app-data-table :deep(.lx-action-cell .ant-btn-link) {
    margin-inline-start: 0;
    padding: 0 2px;
    height: auto;
    line-height: 20px;
    font-size: 11px;
  }
  .app-data-table :deep(.lx-action-cell .ant-tag) {
    margin: 0;
    padding: 0 4px;
    font-size: 11px;
    line-height: 16px;
    height: auto;
    white-space: normal;
    text-align: center;
  }
}
</style>
