<!--
  页面说明：系统管理 - 菜单与权限码管理页（src/LunarXanadu.Frontend/src/views/system/menu/index.vue）
  对应后端：system API 的 /system/menus 系列接口（菜单树查询、页面按钮列表查询、创建/更新同步内嵌按钮、删除）
  核心流程：主列表仅加载目录与页面菜单（includeButtons=false），按钮权限不再作为独立菜单行展示以精简菜单数据量；
           页面菜单（类型 2）的按钮权限统一放在编辑弹窗的“页面按钮权限”区域维护，随页面保存时批量同步；
           弹窗同时维护父级（仅目录/菜单可选）、类型、路由路径、组件路径、图标、权限码及显示/缓存/外链/软删除开关。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 页面标题栏：提示当前页用于配置目录、页面菜单和按钮权限码；新增根菜单与刷新按钮位于表格工具栏左侧 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <span style="font-weight: 600">菜单管理</span>
          <span style="color: rgba(0, 0, 0, 0.45)">配置目录、页面菜单；页面按钮权限在对应页面编辑中维护</span>
        </div>
      </div>

      <!-- 菜单树形表格：仅展示目录与页面菜单，按钮权限在各页面编辑弹窗中维护，减少主列表菜单数据量 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="false"
        :expanded-row-keys="expandedKeys"
        :scroll="{ x: 1250 }"
        @expanded-rows-change="(keys) => (expandedKeys = keys)"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:menu:create')" type="primary" @click="openCreate(null)">
            <template #icon><PlusOutlined /></template>
            新增菜单
          </a-button>
          <a-button @click="loadData">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.refresh') }}
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            <span style="margin-right: 6px">
              <component :is="resolveIcon(record.icon)" v-if="record.icon" />
            </span>
            {{ record.name }}
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="typeColors[record.type] || 'default'">{{ typeLabels[record.type] || '未知' }}</a-tag>
          </template>
          <!-- 路由路径：页面菜单渲染为可点击链接，点击后在当前页面直接跳转到对应功能页面 -->
          <template v-else-if="column.key === 'path'">
            <a
              v-if="record.type === 2 && record.path"
              class="menu-path-link"
              :href="resolveMenuPathHref(record)"
              :title="`打开 ${record.path}`"
              @click.prevent.stop="openMenuPage(record)"
            >
              {{ record.path }}
            </a>
            <span v-else>{{ record.path || '-' }}</span>
          </template>
          <!-- 排序：默认展示数字，点击后切换为输入框；失焦或回车保存，Esc 取消，避免列表默认堆满输入框 -->
          <template v-else-if="column.key === 'sort'">
            <template v-if="can('system:menu:update')">
              <a-input-number
                v-if="editingSortId === record.id"
                v-model:value="editingSortValue"
                size="small"
                :min="0"
                :max="999999"
                :precision="0"
                :disabled="sortSaving"
                style="width: 80px"
                data-testid="menu-sort-input"
                @click.stop
                @blur="commitInlineSort(record)"
                @keyup.enter.stop="commitInlineSort(record)"
                @keyup.esc="cancelInlineSort"
              />
              <span
                v-else
                class="menu-sort-display"
                data-testid="menu-sort-display"
                title="点击修改排序"
                @click.stop="startInlineSortEdit(record)"
              >
                {{ record.sort }}
              </span>
            </template>
            <span v-else>{{ record.sort }}</span>
          </template>
          <template v-else-if="column.key === 'visible'">
            <a-tag :color="record.visible ? 'green' : 'default'">{{ record.visible ? '显示' : '隐藏' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <!-- 仅目录节点允许在列表行内直接新增子页面，页面菜单的按钮统一在编辑弹窗中维护 -->
              <a-button
                v-if="can('system:menu:create') && record.type === 1"
                type="link"
                size="small"
                @click="openCreate(record)"
              >
                新增子项
              </a-button>
              <a-button v-if="can('system:menu:update')" type="link" size="small" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('system:menu:delete')" type="link" size="small" danger @click="handleDelete(record)">{{ t('common.delete') }}</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 菜单编辑弹窗：采用“基本信息 / 按钮权限”标签页分离内容，控制弹窗高度在可视区域内并减少纵向冗长感 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增菜单' : '编辑菜单'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical" class="menu-edit-form">
        <a-tabs v-model:activeKey="modal.tab" class="menu-edit-tabs">
          <!-- 标签页一：基本信息，双列紧凑排布 -->
          <a-tab-pane key="basic">
            <template #tab><span data-testid="menu-tab-basic">基本信息</span></template>
            <a-row :gutter="16">
              <a-col :span="12">
                <a-form-item label="父菜单" name="parentId">
                  <a-tree-select
                    v-model:value="form.parentId"
                    :tree-data="menuTreeSelect"
                    placeholder="不选则为根目录"
                    tree-default-expand-all
                    allow-clear
                  />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="名称" name="name">
                  <a-input v-model:value="form.name" placeholder="目录或页面菜单名称" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="类型" name="type">
                  <a-select v-model:value="form.type" :options="typeOptions" @change="onMenuTypeChange" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="路由路径" name="path">
                  <a-input v-model:value="form.path" placeholder="例如 /system/user" />
                </a-form-item>
              </a-col>
              <a-col v-if="form.type === 2" :span="12">
                <a-form-item label="组件路径" name="component">
                  <a-input
                    v-model:value="form.component"
                    :disabled="!!form.formDefId"
                    :placeholder="form.formDefId ? '关联在线表单后自动使用在线表单运行时组件' : '例如 system/user/index'"
                  />
                </a-form-item>
              </a-col>
              <a-col v-if="form.type === 2" :span="12">
                <a-form-item label="关联在线表单" name="formDefId">
                  <!-- 页面菜单关联在线表单后：菜单点击直接打开该在线表单填写页面；留空则按组件路径打开普通页面 -->
                  <a-select
                    v-model:value="form.formDefId"
                    allow-clear
                    show-search
                    :options="menuFormSelectOptions"
                    :loading="menuFormLoading"
                    option-filter-prop="label"
                    placeholder="不关联（使用组件路径页面）"
                    data-testid="menu-form-def"
                    @change="handleMenuFormChange"
                  />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="图标" name="icon">
                  <!-- 图标可视化选择器：直接点选 Ant Design 图标并支持搜索，无需手动输入图标组件代码 -->
                  <icon-picker v-model="form.icon" placeholder="点击选择图标" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="权限码" name="permissionCode">
                  <a-input v-model:value="form.permissionCode" placeholder="例如 system:user:list" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="排序" name="sort">
                  <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="状态" name="status">
                  <a-select v-model:value="form.status" :options="statusOptions" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="页面选项">
                  <div class="switch-group">
                    <span>显示 <a-switch v-model:checked="form.visible" size="small" /></span>
                    <span>缓存 <a-switch v-model:checked="form.keepAlive" size="small" /></span>
                    <span>外链 <a-switch v-model:checked="form.isExternal" size="small" /></span>
                    <!-- 页面选项“软删除”：控制该页面业务数据删除时是否采用标记删除并保留历史记录 -->
                    <span>软删除 <a-switch v-model:checked="form.softDelete" size="small" data-testid="menu-soft-delete-switch" /></span>
                  </div>
                </a-form-item>
              </a-col>
              <a-col :span="24">
                <a-form-item label="备注" name="remark">
                  <a-textarea v-model:value="form.remark" :rows="2" :maxlength="512" placeholder="选填" />
                </a-form-item>
              </a-col>
            </a-row>
          </a-tab-pane>

          <!-- 标签页二：页面按钮权限（仅页面菜单显示），以紧凑表格行形式集中维护并限制滚动高度 -->
          <a-tab-pane v-if="form.type === 2" key="buttons">
            <template #tab><span data-testid="menu-tab-buttons">按钮权限（{{ form.buttons.length }}）</span></template>
            <div class="button-panel" data-testid="menu-buttons-editor">
              <div class="button-panel-head">
                <span class="button-panel-tip">维护当前页面下的按钮权限码，保存页面时一并同步生效</span>
                <a-button type="primary" size="small" data-testid="menu-button-add" @click="addButton">+ 添加按钮</a-button>
              </div>
              <div v-if="!form.buttons.length" class="button-empty">
                <div class="button-empty-title">暂无按钮权限</div>
                <div class="button-empty-desc">点击右上角“添加按钮”为当前页面配置操作权限码</div>
              </div>
              <template v-else>
                <div class="button-grid button-grid-header">
                  <span>按钮名称</span>
                  <span>权限码</span>
                  <span>关联在线表单</span>
                  <span>排序</span>
                  <span>状态</span>
                  <span>备注</span>
                  <span></span>
                </div>
                <div class="button-grid-list">
                  <div
                    v-for="(btn, index) in form.buttons"
                    :key="btn._key"
                    class="button-grid button-grid-row"
                    :data-testid="`menu-button-row-${index}`"
                  >
                    <a-input
                      v-model:value="btn.name"
                      size="small"
                      placeholder="如 新增用户"
                      :maxlength="64"
                      :data-testid="`menu-button-name-${index}`"
                    />
                    <a-input
                      v-model:value="btn.permissionCode"
                      size="small"
                      placeholder="如 system:user:create"
                      :maxlength="128"
                      :data-testid="`menu-button-code-${index}`"
                    />
                    <a-select
                      v-model:value="btn.formDefId"
                      size="small"
                      allow-clear
                      show-search
                      :options="menuFormSelectOptions"
                      :loading="menuFormLoading"
                      option-filter-prop="label"
                      placeholder="不关联"
                      style="width: 100%"
                      :data-testid="`menu-button-form-${index}`"
                      @change="handleButtonFormChange(btn)"
                    />
                    <a-input-number v-model:value="btn.sort" size="small" :min="0" style="width: 100%" />
                    <a-select v-model:value="btn.status" size="small" :options="statusOptions" style="width: 100%" />
                    <a-input v-model:value="btn.remark" size="small" placeholder="选填" :maxlength="512" />
                    <a-button type="link" size="small" danger style="padding: 0" @click="removeButton(index)">{{ t('common.delete') }}</a-button>
                  </div>
                </div>
              </template>
            </div>
          </a-tab-pane>

          <!-- 标签页三：编码规则，通过表格选择数据表与表字段，自动生成可自由编辑的编码规则模板 -->
          <a-tab-pane v-if="form.type === 2" key="codeRule">
            <template #tab><span data-testid="menu-tab-code-rule">编码规则</span></template>
            <div class="code-rule-panel" data-testid="menu-code-rule-panel">
              <!-- 规则配置头部：选择数据表与目标编码字段 -->
              <div class="code-rule-toolbar">
                <div class="code-rule-toolbar-item">
                  <span class="code-rule-label">编码数据表</span>
                  <a-select
                    v-model:value="form.codeTable"
                    show-search
                    allow-clear
                    :options="codeRuleTableOptions"
                    :loading="codeRuleState.tablesLoading"
                    option-filter-prop="label"
                    placeholder="请选择数据表"
                    style="width: 250px"
                    data-testid="menu-code-rule-table-select"
                    @change="onCodeTableChange"
                  />
                </div>
                <div class="code-rule-toolbar-item">
                  <span class="code-rule-label">编码字段</span>
                  <a-select
                    v-model:value="form.codeField"
                    show-search
                    allow-clear
                    :disabled="!form.codeTable"
                    :options="codeRuleColumnOptions"
                    :loading="codeRuleState.columnsLoading"
                    placeholder="选择生成编码的字段"
                    style="width: 230px"
                    data-testid="menu-code-rule-field-select"
                  />
                </div>
              </div>

              <!-- 两张紧凑表格：左侧选择数据表，右侧勾选参与规则的表字段 -->
              <a-row :gutter="12" class="code-rule-grid">
                <a-col :span="10">
                  <div class="code-rule-subtitle">1. 选择数据表</div>
                  <a-input
                    v-model:value="codeRuleState.tableKeyword"
                    size="small"
                    allow-clear
                    placeholder="搜索表名"
                    style="margin-bottom: 8px"
                  />
                  <app-data-table
                    :show-toolbar="false"
                    row-key="tableName"
                    size="small"
                    :columns="codeRuleTableColumns"
                    :data-source="filteredCodeTables"
                    :loading="codeRuleState.tablesLoading"
                    :pagination="{ pageSize: 5, size: 'small' }"
                    :custom-row="(record) => ({ onClick: () => onCodeTableChange(record.tableName), style: { cursor: 'pointer' } })"
                    :row-class-name="(record) => (form.codeTable === record.tableName ? 'selected-row' : '')"
                    data-testid="menu-code-rule-tables"
                  >
                    <template #bodyCell="{ column, record }">
                      <template v-if="column.key === 'tableName'">
                        <span class="code-rule-table-name">{{ record.tableName }}</span>
                      </template>
                    </template>
                  </app-data-table>
                </a-col>
                <a-col :span="14">
                  <div class="code-rule-subtitle">2. 选择表字段（用于拼接编码）</div>
                  <app-data-table
                    :show-toolbar="false"
                    row-key="columnName"
                    size="small"
                    :columns="codeRuleColumnColumns"
                    :data-source="codeRuleState.columns"
                    :loading="codeRuleState.columnsLoading"
                    :pagination="{ pageSize: 5, size: 'small' }"
                    :custom-row="(record) => ({ onClick: () => toggleCodeRuleField(record.columnName), style: { cursor: 'pointer' } })"
                    :row-class-name="(record) => (form.codeFields.includes(record.columnName) ? 'selected-row' : '')"
                    data-testid="menu-code-rule-fields"
                  >
                    <template #bodyCell="{ column, record }">
                      <template v-if="column.key === 'select'">
                        <a-checkbox
                          :checked="form.codeFields.includes(record.columnName)"
                          @click.stop
                          @change="toggleCodeRuleField(record.columnName)"
                        />
                      </template>
                      <template v-else-if="column.key === 'isPrimaryKey'">
                        <a-tag v-if="record.isPrimaryKey" color="gold">主键</a-tag>
                      </template>
                    </template>
                  </app-data-table>
                </a-col>
              </a-row>

              <!-- 规则模板编辑区：按所选字段生成初始规则后仍可自由修改，并支持快捷插入占位符与测试生成 -->
              <div class="code-rule-editor">
                <div class="code-rule-editor-head">
                  <span class="code-rule-subtitle">3. 自定义编码规则</span>
                  <div class="code-rule-editor-actions">
                    <a-button size="small" :disabled="!form.codeTable" data-testid="menu-code-rule-generate" @click="buildCodeRuleFromFields">
                      <template #icon><ThunderboltOutlined /></template>
                      按所选字段生成规则
                    </a-button>
                    <a-button
                      size="small"
                      :loading="codeRuleState.previewLoading"
                      :disabled="!form.codeTable || !form.codeRule.trim()"
                      data-testid="menu-code-rule-preview"
                      @click="previewCodeRule"
                    >
                      测试生成
                    </a-button>
                  </div>
                </div>
                <a-textarea
                  v-model:value="form.codeRule"
                  :rows="2"
                  :maxlength="512"
                  show-count
                  placeholder="可自由编辑，例如：{name}-{yyyyMMdd}-{seq:4}"
                  data-testid="menu-code-rule-input"
                />
                <div class="code-rule-hint">
                  <span>占位符：<code>{字段名}</code> 取当前记录字段值，<code>{yyyyMMdd}</code> 等日期格式取当前日期，<code>{seq:4}</code> 为按日重置流水号（位数 1-12），其余字符原样输出。</span>
                  <span>新增数据时自动生成该编码字段，编辑数据时编码保持不变。</span>
                </div>
                <div v-if="form.codeFields.length" class="code-rule-tags">
                  <span class="code-rule-tags-label">已选字段：</span>
                  <a-tag v-for="field in form.codeFields" :key="field" color="blue">{{ field }}</a-tag>
                </div>
                <div class="code-rule-tokenbar">
                  <span class="code-rule-tags-label">快捷插入：</span>
                  <a-button v-for="token in codeRuleTokens" :key="token" size="small" class="code-rule-token" @click="appendCodeRuleToken(token)">
                    {{ token }}
                  </a-button>
                </div>
                <a-alert
                  v-if="codeRuleState.preview"
                  type="success"
                  show-icon
                  :message="`生成示例：${codeRuleState.preview}`"
                  data-testid="menu-code-rule-preview-result"
                />
              </div>
            </div>
          </a-tab-pane>

          <!-- 标签页四：数据绑定，为页面菜单绑定一张主表与多张表体（明细表），供打印模板读取主表与表体数据 -->
          <a-tab-pane v-if="form.type === 2" key="dataBinding">
            <template #tab><span data-testid="menu-tab-data-binding">数据绑定</span></template>
            <div class="data-binding-panel" data-testid="menu-data-binding-panel">
              <a-alert
                type="info"
                show-icon
                message="可绑定一张主表和多张表体（明细表）：主表提供单据头字段，表体需配置与主表的关联字段，打印模板可按主表字段与表体明细生成信息区和明细表格。"
                style="margin-bottom: 12px"
              />
              <!-- 多数据源绑定卡片列表：第一张为主表，其余为表体；点击卡片切换下方字段预览 -->
              <div class="data-binding-list">
                <div v-if="!form.dataBindings.length" class="data-binding-empty" data-testid="menu-data-binding-empty">
                  暂未绑定数据表或数据库视图，点击下方“添加主表”开始配置
                </div>
                <div
                  v-for="(binding, bIndex) in form.dataBindings"
                  :key="binding._key"
                  class="data-binding-card"
                  :class="{ active: dataSourceState.activeIndex === bIndex }"
                  :data-testid="`menu-data-binding-row-${bIndex}`"
                  @click="selectDataSourceBinding(bIndex)"
                >
                  <div class="data-binding-card-head">
                    <div class="data-binding-card-title">
                      <a-tag :color="binding.isMaster ? 'blue' : 'purple'">{{ binding.isMaster ? '主表' : '表体' }}</a-tag>
                      <span>{{ binding.name || (binding.isMaster ? '主表' : `表体${bIndex}`) }}</span>
                      <span v-if="binding.dataSourceName" class="data-binding-card-source">{{ binding.dataSourceName }}</span>
                    </div>
                    <div class="data-binding-card-actions">
                      <a-button size="small" type="link" @click.stop="selectDataSourceBinding(bIndex)">查看字段</a-button>
                      <a-button
                        size="small"
                        type="link"
                        danger
                        :data-testid="`menu-data-binding-remove-${bIndex}`"
                        @click.stop="removeDataSourceBinding(bIndex)"
                      >
                        移除
                      </a-button>
                    </div>
                  </div>
                  <a-row :gutter="10">
                    <a-col :span="6">
                      <div class="data-binding-label">{{ binding.isMaster ? '主表名称' : '表体名称' }}</div>
                      <a-input
                        v-model:value="binding.name"
                        size="small"
                        :maxlength="64"
                        :placeholder="binding.isMaster ? '主表' : '表体'"
                        :data-testid="bIndex === 0 ? 'menu-data-binding-name' : `menu-data-binding-name-${bIndex}`"
                        @click.stop
                      />
                    </a-col>
                    <a-col :span="6">
                      <div class="data-binding-label">数据源类型</div>
                      <a-select
                        v-model:value="binding.dataSourceType"
                        size="small"
                        allow-clear
                        placeholder="数据源类型"
                        :options="dataSourceTypeOptions"
                        style="width: 100%"
                        :data-testid="bIndex === 0 ? 'menu-data-source-type' : `menu-data-source-type-${bIndex}`"
                        @click.stop
                        @change="(value) => onBindingTypeChange(binding, value)"
                      />
                    </a-col>
                    <a-col :span="12">
                      <div class="data-binding-label">数据表 / 视图</div>
                      <a-select
                        v-model:value="binding.dataSourceName"
                        size="small"
                        show-search
                        allow-clear
                        :disabled="!binding.dataSourceType"
                        :loading="!!dataSourceState.loadingTypes[binding.dataSourceType]"
                        :options="dataSourceObjectOptionsFor(binding.dataSourceType)"
                        option-filter-prop="value"
                        placeholder="请选择数据表或数据库视图"
                        style="width: 100%"
                        :data-testid="bIndex === 0 ? 'menu-data-source-name' : `menu-data-source-name-${bIndex}`"
                        @click.stop
                        @change="(value) => onBindingNameChange(binding, value)"
                      />
                    </a-col>
                  </a-row>
                  <!-- 表体绑定需要配置关联字段：主表字段取自当前主表数据源，表体字段取自当前表体数据源 -->
                  <a-row v-if="!binding.isMaster" :gutter="10" class="data-binding-card-row">
                    <a-col :span="12">
                      <div class="data-binding-label">关联主表字段</div>
                      <a-select
                        v-model:value="binding.masterField"
                        size="small"
                        :options="masterFieldOptions"
                        :loading="dataSourceState.fieldsLoading"
                        :disabled="!masterFieldOptions.length"
                        show-search
                        option-filter-prop="value"
                        placeholder="选择主表关联字段"
                        style="width: 100%"
                        :data-testid="`menu-data-binding-master-field-${bIndex}`"
                        @click.stop
                      />
                    </a-col>
                    <a-col :span="12">
                      <div class="data-binding-label">关联表体字段</div>
                      <a-select
                        v-model:value="binding.detailField"
                        size="small"
                        :options="bindingFieldOptions(binding)"
                        :loading="dataSourceState.fieldsLoading"
                        :disabled="!binding._fields?.length"
                        show-search
                        option-filter-prop="value"
                        placeholder="选择表体关联字段"
                        style="width: 100%"
                        :data-testid="`menu-data-binding-detail-field-${bIndex}`"
                        @click.stop
                      />
                    </a-col>
                  </a-row>
                </div>
              </div>
              <div class="data-binding-toolbar">
                <a-button type="dashed" size="small" data-testid="menu-data-binding-add" @click="addDataSourceBinding">
                  <template #icon><PlusOutlined /></template>
                  {{ masterBindingExists ? '添加表体' : '添加主表' }}
                </a-button>
                <span class="data-binding-tip">第一张绑定为主表，其余为表体（明细表）；表体按关联字段读取对应主表记录的明细行。</span>
              </div>
              <div class="data-binding-fields">
                <div class="data-binding-label">
                  字段预览{{ activeDataSourceBinding ? `（${activeDataSourceBinding.name || (activeDataSourceBinding.isMaster ? '主表' : '表体')}，共 ${activeDataSourceFields.length} 个字段）` : '' }}
                </div>
                <app-data-table
                  :show-toolbar="false"
                  row-key="name"
                  size="small"
                  :columns="dataSourceFieldColumns"
                  :data-source="activeDataSourceFields"
                  :loading="dataSourceState.fieldsLoading"
                  :pagination="{ pageSize: 5, size: 'small' }"
                  data-testid="menu-data-source-fields"
                >
                  <template #bodyCell="{ column, record }">
                    <template v-if="column.key === 'isPrimaryKey'">
                      <a-tag v-if="record.isPrimaryKey" color="gold">主键</a-tag>
                    </template>
                    <template v-else-if="column.key === 'isNullable'">
                      <span>{{ record.isNullable ? '可空' : '非空' }}</span>
                    </template>
                  </template>
                </app-data-table>
              </div>
            </div>
          </a-tab-pane>
        </a-tabs>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：树形菜单维护、父菜单树选择转换与权限码配置 =====
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue';
import { useRouter } from 'vue-router';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, ThunderboltOutlined } from '@ant-design/icons-vue';
import IconPicker from '../../../components/IconPicker.vue';
import {
  createMenu,
  deleteMenu,
  getMenuButtons,
  getMenuCodeRuleColumns,
  getMenuCodeRuleTables,
  getMenu,
  getMenuDataSourceFields,
  getMenuDataSources,
  getMenuFormOptions,
  getMenuTree,
  previewMenuCodeRule,
  updateMenu,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { resolveIcon } from '../../../utils/icons';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();
// 路由实例：用于把菜单路由路径解析为完整前端 URL，供路由路径列链接直接打开对应功能页面
const router = useRouter();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 菜单树加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 菜单树形列表数据（目录 -> 菜单 -> 按钮的嵌套结构），直接作为表格 dataSource
const rows = ref([]);
// 表格当前展开的行 ID 集合，加载后默认全部展开，用户折叠/展开时由表格事件同步
const expandedKeys = ref([]);

// 菜单类型元数据：1=目录、2=菜单（按钮权限作为页面的内嵌子项维护，不再作为独立菜单类型在主表单中选择）
const typeLabels = { 1: '目录', 2: '菜单' };
const typeColors = { 1: 'blue', 2: 'green' };
// 选项由公共字典 menu_type 动态加载，数组内容为接口失败时的兜底选项
const typeOptions = useDictOptions('menu_type', [
  { value: 1, label: '目录' },
  { value: 2, label: '菜单' },
], { valueType: 'number', filter: (item) => item.value !== 3 });
// 状态选项：1=启用、0=禁用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });

// 表格列定义：名称（左侧固定）、类型、路由路径、组件路径、权限码、排序、显示、状态与右侧固定操作列
const columns = [
  { title: '名称', dataIndex: 'name', key: 'name', width: 220, fixed: 'left' },
  { title: '类型', dataIndex: 'type', key: 'type', width: 80 },
  { title: '路由路径', dataIndex: 'path', key: 'path', width: 170 },
  { title: '组件路径', dataIndex: 'component', key: 'component', width: 190 },
  { title: '权限码', dataIndex: 'permissionCode', key: 'permissionCode', width: 200 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 100 },
  { title: '显示', dataIndex: 'visible', key: 'visible', width: 80 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 80 },
  { title: t('common.actions'), key: 'actions', width: 210, fixed: 'right' },
];

// 编码规则标签页状态：可选数据表清单、当前表字段元数据、搜索关键词与规则生成预览结果
const codeRuleState = reactive({
  tables: [],
  tablesLoading: false,
  tablesLoaded: false,
  tableKeyword: '',
  columns: [],
  columnsLoading: false,
  previewLoading: false,
  preview: '',
});

// 编码规则数据表选择表格列：表名、表业务注释与字段数量，便于识别数据表用途
const codeRuleTableColumns = [
  { title: '表名', dataIndex: 'tableName', key: 'tableName', width: 160, ellipsis: true },
  { title: '表注释', dataIndex: 'comment', key: 'comment', ellipsis: true },
  { title: '字段数', dataIndex: 'columnCount', key: 'columnCount', width: 64 },
];

// 编码规则字段表格列：勾选列、字段名、字段注释、类型与主键标记
const codeRuleColumnColumns = [
  { title: '选', key: 'select', width: 42 },
  { title: '字段名', dataIndex: 'columnName', key: 'columnName', width: 120, ellipsis: true },
  { title: '字段注释', dataIndex: 'comment', key: 'comment', ellipsis: true },
  { title: '类型', dataIndex: 'dataType', key: 'dataType', width: 92, ellipsis: true },
  { title: '主键', dataIndex: 'isPrimaryKey', key: 'isPrimaryKey', width: 56 },
];

// 编码规则快捷插入占位符：日期格式与不同位数流水号
const codeRuleTokens = ['{yyyyMMdd}', '{yyyyMMddHHmmss}', '{seq:4}', '{seq:6}'];

// 数据绑定标签页状态：按数据源类型缓存可选对象清单、加载标记与当前字段预览选中的绑定索引
const dataSourceState = reactive({
  objectCache: {},
  loadingTypes: {},
  fieldsLoading: false,
  activeIndex: 0,
});
// 数据绑定局部 key 生成器：v-for 渲染多张绑定卡片时保持输入控件状态稳定
let dataBindingKeySeed = 0;
const nextDataBindingKey = () => `dbind-${++dataBindingKeySeed}`;
// 数据绑定类型选项：table 数据表、view 数据库视图
// 选项由公共字典 data_source_type 动态加载，数组内容为接口失败时的兜底选项
const dataSourceTypeOptions = useDictOptions('data_source_type', [
  { value: 'table', label: '数据表' },
  { value: 'view', label: '数据库视图' },
], { valueType: 'string' });
// 主表绑定：用于控制“添加表体/添加主表”按钮文案与表体关联字段下拉选项
const masterBinding = computed(() => form.dataBindings.find((item) => item.isMaster));
// 是否存在主表绑定
const masterBindingExists = computed(() => !!masterBinding.value);
// 当前字段预览选中的绑定：编辑与点击卡片时切换
const activeDataSourceBinding = computed(() => form.dataBindings[dataSourceState.activeIndex] || null);
// 当前选中绑定的字段列表，驱动字段预览表格
const activeDataSourceFields = computed(() => activeDataSourceBinding.value?._fields || []);
// 表体关联主表字段下拉选项：来自主表绑定的字段元数据
const masterFieldOptions = computed(() => buildFieldSelectOptions(masterBinding.value?._fields || []));
// 数据源对象下拉选项：按数据源类型从缓存生成，展示对象名与字段数量
function dataSourceObjectOptionsFor(type) {
  return (dataSourceState.objectCache[type] || []).map((item) => ({
    value: item.name,
    label: `${item.name}（${item.columnCount} 个字段）`,
  }));
}
// 字段下拉选项：展示字段名与中文注释，便于选择表体关联字段
function buildFieldSelectOptions(fields) {
  return (fields || []).map((item) => ({
    value: item.name,
    label: item.comment ? `${item.name}（${item.comment}）` : item.name,
  }));
}
// 指定表体绑定的可关联字段下拉选项
function bindingFieldOptions(binding) {
  return buildFieldSelectOptions(binding?._fields || []);
}
// 数据绑定字段预览列：字段名、中文注释、类型、主键与可空说明
const dataSourceFieldColumns = [
  { title: '字段名', dataIndex: 'name', key: 'name', width: 160, ellipsis: true },
  { title: '字段注释', dataIndex: 'comment', key: 'comment', ellipsis: true },
  { title: '类型', dataIndex: 'dataType', key: 'dataType', width: 110, ellipsis: true },
  { title: '主键', key: 'isPrimaryKey', width: 64 },
  { title: '约束', key: 'isNullable', width: 64 },
];

// 下拉选择框使用的数据表选项，展示表名与字段数量便于识别
const codeRuleTableOptions = computed(() =>
  codeRuleState.tables.map((item) => ({
    value: item.tableName,
    label: `${item.tableName}（${item.columnCount} 个字段）`,
  })),
);

// 下拉选择框使用的字段选项，主键字段附带标记便于选择编码字段
const codeRuleColumnOptions = computed(() =>
  codeRuleState.columns.map((item) => ({
    value: item.columnName,
    label: item.isPrimaryKey ? `${item.columnName}（主键）` : item.columnName,
  })),
);

// 按搜索关键词过滤数据表列表，支持按表名模糊筛选
const filteredCodeTables = computed(() => {
  const keyword = codeRuleState.tableKeyword.trim().toLowerCase();
  if (!keyword) return codeRuleState.tables;
  return codeRuleState.tables.filter((item) => item.tableName.toLowerCase().includes(keyword));
});

// 递归转换菜单树为 TreeSelect 数据：过滤按钮类型（按钮不能作为父级），仅保留目录/菜单并保留 children 层级
function mapParentNodes(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: node.name,
      value: node.id,
      ...(node.children?.length ? { children: mapParentNodes(node.children) } : {}),
    }));
}
// 父菜单树选择数据：顶层补充“根目录”（value=0），children 为过滤后的目录/菜单树
const menuTreeSelect = computed(() => [
  { title: '根目录', value: 0, children: mapParentNodes(rows.value) },
]);

// 深度优先收集树中全部菜单 ID，用于加载后默认展开所有层级
function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.id);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID，
// tab 记录当前选中的标签页（basic=基本信息，buttons=按钮权限），用于避免弹窗内容纵向堆叠过长
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null, tab: 'basic' });
// 菜单表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 可关联在线表单选项原始数据与加载状态；转换为下拉选项供页面菜单与按钮关联表单选择
const menuFormOptions = ref([]);
const menuFormLoading = ref(false);
const menuFormSelectOptions = computed(() =>
  menuFormOptions.value.map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })),
);
// 加载启用中的在线表单选项；失败时保持空选项不阻断菜单编辑
async function loadMenuFormOptions() {
  menuFormLoading.value = true;
  try {
    menuFormOptions.value = (await getMenuFormOptions()) || [];
  } catch {
    menuFormOptions.value = [];
  } finally {
    menuFormLoading.value = false;
  }
}
// 页面内嵌按钮行的本地 key 生成器：用于 v-for 稳定渲染新增但尚未保存到后端的按钮行
let buttonKeySeed = 0;
// 生成按钮行本地唯一 key，避免新增行使用 index 导致输入框状态错位
const nextButtonKey = () => `btn-${++buttonKeySeed}`;
// 生成默认菜单表单：默认类型为目录、父级为根目录(0)、显示且启用，并初始化空的页面按钮权限列表
const emptyForm = () => ({
  parentId: 0,
  name: '',
  type: 1,
  path: '',
  component: '',
  formDefId: undefined,
  permissionCode: '',
  icon: '',
  sort: 0,
  visible: true,
  keepAlive: false,
  isExternal: false,
  // 页面选项“软删除”：默认关闭，开启后该页面业务数据删除采用标记删除方式
  softDelete: false,
  status: 1,
  remark: '',
  buttons: [],
  dataBindings: [],
  codeTable: '',
  codeField: '',
  codeFields: [],
  codeRule: '',
});
// 菜单新增/编辑弹窗的响应式表单数据（buttons 保存当前页面内嵌的按钮权限行）
const form = reactive(emptyForm());
// 表单校验规则：菜单名称与类型必填
const rules = {
  name: [{ required: true, message: '请输入名称' }],
  type: [{ required: true, message: '请选择类型' }],
};

// 行内排序保存前的原始值映射（菜单 ID -> 最近一次成功保存的排序值），用于变更判断与失败回滚
const savedSortMap = new Map();
// 当前正在行内编辑排序的菜单 ID，为 null 时排序列展示普通数字而不是输入框
const editingSortId = ref(null);
// 当前行内编辑中的排序草稿值
const editingSortValue = ref(0);
// 排序行内保存提交中标记，防止回车与失焦同时触发重复保存
const sortSaving = ref(false);

// 递归记录菜单树中每个节点的当前排序值，加载菜单树后调用
function rememberMenuSorts(nodes) {
  for (const node of nodes || []) {
    savedSortMap.set(node.id, Number(node.sort) || 0);
    if (node.children?.length) {
      rememberMenuSorts(node.children);
    }
  }
}

// 将菜单路由路径解析为可直接打开的地址：外链原样返回，站内路由使用 vue-router 解析带基础路径的 href
function resolveMenuPathHref(record) {
  const path = String(record.path || '').trim();
  if (!path) return '#';
  if (/^https?:\/\//i.test(path)) return path;
  return router.resolve(path).href;
}

// 点击路由路径后在当前页面直接跳转到对应功能页面：站内路由走前端路由跳转，外链在当前页打开
function openMenuPage(record) {
  const path = String(record.path || '').trim();
  if (!path) return;
  if (/^https?:\/\//i.test(path)) {
    window.location.assign(path);
    return;
  }
  router.push(path);
}

// 构造行内修改排序提交给更新菜单接口的完整请求体：保留当前行其他配置（含编码规则）不变，仅覆盖排序值
function buildMenuPayloadForSort(record, sort) {
  return {
    parentId: record.parentId ?? 0,
    name: record.name,
    type: record.type,
    path: record.path || null,
    component: record.type === 2 ? record.component || null : null,
    // 行内修改排序保留页面菜单关联的在线表单，避免被覆盖清空
    formDefId: record.type === 1 ? null : (record.formDefId || null),
    permissionCode: record.permissionCode || null,
    icon: record.icon || null,
    sort,
    visible: !!record.visible,
    keepAlive: !!record.keepAlive,
    isExternal: !!record.isExternal,
    // 行内修改排序时保留原软删除配置，避免覆盖页面选项
    softDelete: !!record.softDelete,
    status: record.status ?? 1,
    remark: record.remark || null,
    dataSourceType: record.type === 2 ? record.dataSourceType || null : null,
    dataSourceName: record.type === 2 ? record.dataSourceName || null : null,
    codeTable: record.type === 2 ? record.codeTable || null : null,
    codeField: record.type === 2 ? record.codeField || null : null,
    codeFields: record.type === 2 && Array.isArray(record.codeFields) ? [...record.codeFields] : [],
    codeRule: record.type === 2 ? record.codeRule || null : null,
  };
}

// 点击排序数字进入行内编辑：记录当前编辑行与草稿值，并聚焦输入框方便直接修改
function startInlineSortEdit(record) {
  if (!can('system:menu:update') || sortSaving.value) return;
  editingSortId.value = record.id;
  editingSortValue.value = Number(record.sort) || 0;
  nextTick(() => {
    const input = document.querySelector('[data-testid="menu-sort-input"] input');
    if (input) {
      input.focus();
      input.select?.();
    }
  });
}

// 取消行内排序编辑：按 Esc 或校验不通过时退出输入框状态，不改动原排序值
function cancelInlineSort() {
  if (sortSaving.value) return;
  editingSortId.value = null;
}

// 提交行内排序修改：失焦或回车时校验非负整数并调用更新菜单接口，成功后刷新菜单树，失败时恢复显示原值
async function commitInlineSort(record) {
  if (editingSortId.value !== record.id || sortSaving.value) return;
  const previousSort = savedSortMap.get(record.id) ?? 0;
  const rawSort = Number(editingSortValue.value);
  if (!Number.isFinite(rawSort) || rawSort < 0) {
    message.warning('排序值必须为大于等于 0 的数字');
    editingSortId.value = null;
    return;
  }
  const nextSort = Math.trunc(rawSort);
  if (nextSort === previousSort) {
    editingSortId.value = null;
    return;
  }
  sortSaving.value = true;
  try {
    await updateMenu(record.id, buildMenuPayloadForSort(record, nextSort));
    savedSortMap.set(record.id, nextSort);
    editingSortId.value = null;
    message.success('排序已更新');
    await loadData();
  } catch {
    editingSortId.value = null;
  } finally {
    sortSaving.value = false;
  }
}

// 加载菜单管理主列表树：传 includeButtons=false 仅加载目录与页面菜单，减少主表格行数；
// 加载成功后自动展开全部节点，按钮权限不在此处加载而由编辑弹窗按页面单独请求。
async function loadData() {
  loading.value = true;
  try {
    const data = await getMenuTree({ includeButtons: false });
    rows.value = data || [];
    // 记录每行原始排序值，用于行内修改排序时判断是否真的发生变更以及保存失败时回滚
    rememberMenuSorts(rows.value);
    // 每次重新加载后展开整棵树，便于一次查看完整菜单层级
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 打开新增菜单弹窗：从目录行内新增子项时继承父级并创建页面菜单，从工具栏新增时默认创建根级目录
function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  modal.tab = 'basic';
  Object.assign(form, emptyForm());
  // 新增菜单时清空编码规则字段表格与数据绑定缓存，避免残留上一次编辑的数据
  codeRuleState.columns = [];
  codeRuleState.preview = '';
  resetDataSourceState();
  if (parent) {
    form.parentId = parent.id;
    // 目录下新增子项默认为页面菜单（按钮权限在页面编辑弹窗内维护）
    form.type = 2;
  } else {
    form.parentId = 0;
    form.type = 1;
  }
  loadMenuFormOptions();
  modal.open = true;
}

// 将菜单行数据回填到表单并切换编辑模式；页面类型菜单并行加载菜单详情（含主表/表体数据绑定）与内嵌按钮列表
async function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  modal.tab = 'basic';
  loadMenuFormOptions();
  // 详情接口返回完整 dataBindings，树列表行只保留兼容单表字段，因此编辑时以详情为准。
  const [detail, buttons] = await Promise.all([
    getMenu(record.id).catch(() => null),
    record.type === 2 ? getMenuButtons(record.id).catch(() => []) : Promise.resolve([]),
  ]);
  const menuData = detail || record;
  Object.assign(form, {
    parentId: menuData.parentId ?? 0,
    name: menuData.name || '',
    type: menuData.type,
    path: menuData.path || '',
    component: menuData.component || '',
    formDefId: menuData.formDefId || undefined,
    permissionCode: menuData.permissionCode || '',
    icon: menuData.icon || '',
    sort: menuData.sort ?? 0,
    visible: !!menuData.visible,
    keepAlive: !!menuData.keepAlive,
    isExternal: !!menuData.isExternal,
    softDelete: !!menuData.softDelete,
    status: menuData.status ?? 1,
    remark: menuData.remark || '',
    buttons: (buttons || []).map((item) => ({
      id: item.id,
      name: item.name || '',
      permissionCode: item.permissionCode || '',
      sort: item.sort ?? 0,
      status: item.status ?? 1,
      remark: item.remark || '',
      formDefId: item.formDefId || undefined,
      _key: nextButtonKey(),
    })),
    dataBindings: mapBindingsFromMenu(menuData),
    codeTable: menuData.codeTable || '',
    codeField: menuData.codeField || '',
    codeFields: Array.isArray(menuData.codeFields) ? [...menuData.codeFields] : [],
    codeRule: menuData.codeRule || '',
  });
  // 编辑菜单时清空表字段缓存与数据源缓存，切换到对应标签页时按已选配置重新加载字段并回显。
  codeRuleState.columns = [];
  codeRuleState.preview = '';
  resetDataSourceState();
  modal.open = true;
}

// 在页面按钮编辑区追加一行空白按钮配置，默认启用并按当前按钮数量给出顺序值
function addButton() {
  form.buttons.push({
    id: null,
    name: '',
    permissionCode: '',
    formDefId: undefined,
    sort: form.buttons.length + 1,
    status: 1,
    remark: '',
    _key: nextButtonKey(),
  });
}
// 页面菜单选择在线表单：自动填充固定运行时组件路径与默认访问地址，便于直接挂到侧边栏打开表单内容
function handleMenuFormChange(value) {
  if (!value) return;
  form.component = 'system/form/runtime/index';
  if (!form.path || /^\/online-form\//.test(String(form.path).trim())) {
    form.path = `/online-form/${value}`;
  }
  if (!String(form.permissionCode || '').trim()) {
    form.permissionCode = `online:form:${value}`;
  }
}
// 按钮选择关联在线表单：权限码为空时自动生成唯一按钮权限码，避免用户重复配置
function handleButtonFormChange(btn) {
  if (btn?.formDefId && !String(btn.permissionCode || '').trim()) {
    btn.permissionCode = `online:form:${btn.formDefId}`;
  }
}

// 删除页面按钮编辑区中的指定行；已有按钮在保存页面时由后端识别并软删除
function removeButton(index) {
  form.buttons.splice(index, 1);
}

// 菜单类型变更拦截：页面下若已配置按钮权限，则不允许直接改回目录类型，避免按钮挂在目录下形成非法层级
function onMenuTypeChange(value) {
  if (value !== 2 && form.buttons.length > 0) {
    message.warning('当前页面下存在按钮权限，请先删除按钮后再修改类型');
    form.type = 2;
  }
  // 切换为目录类型时按钮权限与编码规则标签页会被隐藏，主动切回基本信息避免停留在不可见标签页
  if (form.type !== 2) {
    modal.tab = 'basic';
    form.formDefId = undefined;
    form.dataBindings = [];
    resetDataSourceState();
    form.codeTable = '';
    form.codeField = '';
    form.codeFields = [];
    form.codeRule = '';
    codeRuleState.columns = [];
    codeRuleState.preview = '';
  }
}

// 保存菜单：校验页面字段与内嵌按钮配置后，按创建/编辑模式提交；
// 页面类型会携带 buttons 数组，由后端在同一事务内同步新增、更新和软删除该页面的按钮权限节点。
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  if (form.type === 2) {
    const codes = new Set();
    for (const btn of form.buttons) {
      const name = String(btn.name || '').trim();
      const code = String(btn.permissionCode || '').trim();
      if (!name || !code) {
        message.warning('请填写按钮名称和权限码');
        return;
      }
      if (codes.has(code.toLowerCase())) {
        message.warning(`页面内按钮权限码重复：${code}`);
        return;
      }
      codes.add(code.toLowerCase());
    }
    // 数据绑定保存前校验：名称唯一且非空、数据源完整、表体必须选择主表关联字段与表体关联字段。
    const bindingNames = new Set();
    for (const binding of form.dataBindings) {
      const name = String(binding.name || '').trim();
      if (!name) {
        message.warning('请填写数据绑定名称');
        return;
      }
      if (name.includes('.')) {
        message.warning('数据绑定名称不能包含英文句点');
        return;
      }
      if (bindingNames.has(name.toLowerCase())) {
        message.warning(`数据绑定名称重复：${name}`);
        return;
      }
      bindingNames.add(name.toLowerCase());
      if (!binding.dataSourceType || !binding.dataSourceName) {
        message.warning(`请选择数据绑定「${name}」的数据源类型和数据表/视图`);
        return;
      }
      if (!binding.isMaster && (!binding.masterField || !binding.detailField)) {
        message.warning(`请为表体「${name}」选择关联主表字段和关联表体字段`);
        return;
      }
    }
    if (form.dataBindings.length && !form.dataBindings.some((item) => item.isMaster)) {
      message.warning('数据绑定必须包含一张主表');
      return;
    }
  }

  modal.saving = true;
  // 主表绑定用于同步兼容旧单表字段，多表绑定列表由 dataBindings 提交给后端校验与持久化。
  const masterDataBinding = form.dataBindings.find((item) => item.isMaster);
  const payload = {
    parentId: form.parentId ?? 0,
    name: form.name.trim(),
    type: form.type,
    path: form.path?.trim() || null,
    component: form.type === 2 ? form.component?.trim() || null : null,
    formDefId: form.type === 1 ? null : (form.formDefId || null),
    permissionCode: form.permissionCode?.trim() || null,
    icon: form.icon?.trim() || null,
    sort: form.sort || 0,
    visible: form.visible,
    keepAlive: form.keepAlive,
    isExternal: form.isExternal,
    softDelete: form.softDelete,
    status: form.status,
    remark: form.remark?.trim() || null,
    buttons:
      form.type === 2
        ? form.buttons.map(({ _key, ...btn }) => ({
            id: btn.id || null,
            name: String(btn.name || '').trim(),
            permissionCode: String(btn.permissionCode || '').trim(),
            sort: btn.sort || 0,
            status: btn.status ?? 1,
            remark: btn.remark?.trim() || null,
            formDefId: btn.formDefId || null,
          }))
        : undefined,
    // 数据绑定：页面菜单可绑定一张主表与多张表体（明细表），同时提交主表到旧单表字段兼容老接口。
    dataBindings:
      form.type === 2
        ? form.dataBindings.map((binding, index) => ({
            name: String(binding.name || '').trim(),
            isMaster: !!binding.isMaster,
            dataSourceType: binding.dataSourceType,
            dataSourceName: binding.dataSourceName,
            masterField: binding.isMaster ? null : binding.masterField || null,
            detailField: binding.isMaster ? null : binding.detailField || null,
            sort: index,
          }))
        : null,
    dataSourceType: form.type === 2 ? masterDataBinding?.dataSourceType || null : null,
    dataSourceName: form.type === 2 ? masterDataBinding?.dataSourceName || null : null,
    // 编码规则随菜单详情一并保存；后端校验表/字段/模板合法性，未配置时各字段为空
    codeTable: form.type === 2 ? form.codeTable?.trim() || null : null,
    codeField: form.type === 2 ? form.codeField?.trim() || null : null,
    codeFields: form.type === 2 ? [...form.codeFields] : [],
    codeRule: form.type === 2 ? form.codeRule?.trim() || null : null,
  };
  try {
    // 按弹窗模式调用创建或更新接口，成功后关闭弹窗并刷新菜单树
    if (modal.mode === 'create') {
      await createMenu(payload);
      message.success('新增成功');
    } else {
      await updateMenu(modal.editingId, payload);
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

// 删除菜单：二次确认并提示存在下级目录/页面不可删；页面删除会级联删除内嵌按钮并清理角色关联，成功后刷新菜单树
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除「${record.name}」？`,
    content: '存在下级目录或页面时不能删除；删除页面时会同时删除其按钮权限并清理相关角色授权关联。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteMenu(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 加载编码规则可选数据表：首次打开编码规则标签页时懒加载并缓存，接口失败由拦截器统一提示
async function loadCodeRuleTables() {
  if (codeRuleState.tablesLoaded || codeRuleState.tablesLoading) return;
  codeRuleState.tablesLoading = true;
  try {
    codeRuleState.tables = (await getMenuCodeRuleTables()) || [];
    codeRuleState.tablesLoaded = true;
  } catch {
    // 错误提示由请求拦截器处理，保留空列表等待用户重试
  } finally {
    codeRuleState.tablesLoading = false;
  }
}

// 加载指定数据表的字段元数据，并按回显参数恢复编码字段与已选字段；切换数据表时自动尝试选中 code 字段
async function loadCodeRuleColumns(tableName, options = {}) {
  const { restoreFields = [], restoreField = '' } = options;
  codeRuleState.preview = '';
  if (!tableName) {
    codeRuleState.columns = [];
    return;
  }
  codeRuleState.columnsLoading = true;
  try {
    const columns = (await getMenuCodeRuleColumns(tableName)) || [];
    codeRuleState.columns = columns;
    const names = columns.map((item) => item.columnName);
    // 编辑回显时只保留当前表中真实存在的已选字段，避免历史配置字段被删除后出现脏数据
    form.codeFields = restoreFields.filter((field) => names.includes(field));
    if (restoreField && names.includes(restoreField)) {
      form.codeField = restoreField;
    } else if (!form.codeField || !names.includes(form.codeField)) {
      // 默认编码字段优先选择 code，其次选择首个非主键文本字段，最后退回首列，避免用户选表后未选字段导致保存校验失败
      const defaultField =
        columns.find((item) => item.columnName.toLowerCase() === 'code') ||
        columns.find((item) => !item.isPrimaryKey && /char|text/i.test(item.dataType || '')) ||
        columns[0];
      form.codeField = defaultField?.columnName || '';
    }
  } catch {
    codeRuleState.columns = [];
  } finally {
    codeRuleState.columnsLoading = false;
  }
}

// 切换数据表：重置目标编码字段与已选字段并加载新表字段列表，避免残留上一张表的字段名
function onCodeTableChange(tableName) {
  form.codeTable = tableName || '';
  form.codeField = '';
  form.codeFields = [];
  codeRuleState.columns = [];
  codeRuleState.preview = '';
  if (form.codeTable) {
    loadCodeRuleColumns(form.codeTable);
  }
}

// 勾选/取消勾选表字段：用于后续按所选字段自动生成编码规则模板
function toggleCodeRuleField(columnName) {
  if (form.codeFields.includes(columnName)) {
    form.codeFields = form.codeFields.filter((field) => field !== columnName);
  } else {
    form.codeFields = [...form.codeFields, columnName];
  }
  codeRuleState.preview = '';
}

// 按所选字段生成默认编码规则：字段占位符依次拼接，并在末尾追加日期与 4 位每日流水号；生成后仍可在输入框中自由修改
function buildCodeRuleFromFields() {
  const fieldTokens = form.codeFields.map((field) => `{${field}}`);
  form.codeRule = [...fieldTokens, '{yyyyMMdd}', '{seq:4}'].join('-');
  codeRuleState.preview = '';
}

// 在规则模板末尾快捷插入系统占位符（日期/流水号），方便用户组合自定义规则
function appendCodeRuleToken(token) {
  form.codeRule = `${form.codeRule || ''}${token}`;
  codeRuleState.preview = '';
}

// 测试生成：将当前表所有字段以“示例”作为示例值提交后端预览规则，校验规则语法并展示渲染结果，不占用真实流水号
async function previewCodeRule() {
  if (!form.codeTable || !form.codeRule.trim()) return;
  const fieldValues = {};
  for (const column of codeRuleState.columns) {
    fieldValues[column.columnName] = '示例';
  }
  codeRuleState.previewLoading = true;
  try {
    const result = await previewMenuCodeRule({
      tableName: form.codeTable,
      rule: form.codeRule.trim(),
      fieldValues,
    });
    codeRuleState.preview = result?.code || '';
  } catch {
    codeRuleState.preview = '';
  } finally {
    codeRuleState.previewLoading = false;
  }
}

// 打开编码规则标签页时按需加载表清单与已选表字段，保证编辑回显与新建选择都能看到数据表表格
async function ensureCodeRuleLoaded() {
  await loadCodeRuleTables();
  if (form.codeTable && codeRuleState.columns.length === 0) {
    await loadCodeRuleColumns(form.codeTable, {
      restoreFields: [...form.codeFields],
      restoreField: form.codeField,
    });
  }
}

// 重置数据绑定缓存与激活绑定索引：切换菜单/类型或关闭后重新编辑时调用
function resetDataSourceState() {
  dataSourceState.objectCache = {};
  dataSourceState.loadingTypes = {};
  dataSourceState.fieldsLoading = false;
  dataSourceState.activeIndex = 0;
}

// 创建一条本地数据绑定配置：主表不保存关联字段，表体通过 masterField/detailField 关联主表
function createDataSourceBinding(isMaster, name) {
  return {
    _key: nextDataBindingKey(),
    name,
    isMaster,
    dataSourceType: undefined,
    dataSourceName: undefined,
    masterField: undefined,
    detailField: undefined,
    _fields: [],
    _fieldsLoaded: false,
  };
}

// 将后端返回的数据绑定 DTO 转换为弹窗编辑结构，补充本地 key 与字段缓存标记
function mapBindingFromDto(item, index) {
  return {
    _key: nextDataBindingKey(),
    name: item.name || (item.isMaster ? '主表' : `表体${index}`),
    isMaster: !!item.isMaster,
    dataSourceType: item.dataSourceType || undefined,
    dataSourceName: item.dataSourceName || undefined,
    masterField: item.masterField || undefined,
    detailField: item.detailField || undefined,
    _fields: [],
    _fieldsLoaded: false,
  };
}

// 将菜单详情转换为弹窗数据绑定列表；旧单表菜单无绑定列表时按旧字段补一条主表绑定
function mapBindingsFromMenu(menuData) {
  const list = Array.isArray(menuData?.dataBindings) ? menuData.dataBindings : [];
  if (list.length) {
    return list.map(mapBindingFromDto);
  }
  if (menuData?.dataSourceType && menuData?.dataSourceName) {
    return [
      mapBindingFromDto(
        {
          name: '主表',
          isMaster: true,
          dataSourceType: menuData.dataSourceType,
          dataSourceName: menuData.dataSourceName,
        },
        0,
      ),
    ];
  }
  return [];
}

// 添加数据绑定：没有主表时添加主表，否则追加表体并自动编号名称
function addDataSourceBinding() {
  const hasMaster = form.dataBindings.some((item) => item.isMaster);
  if (!hasMaster && form.dataBindings.length > 0) {
    // 兜底修复历史异常状态：若列表中只有表体，先将第一条提升为主表再添加新表体。
    const first = form.dataBindings[0];
    first.isMaster = true;
    first.masterField = undefined;
    first.detailField = undefined;
    form.dataBindings.push(createDataSourceBinding(false, `表体${form.dataBindings.length}`));
  } else if (hasMaster) {
    const detailCount = form.dataBindings.filter((item) => !item.isMaster).length;
    form.dataBindings.push(createDataSourceBinding(false, `表体${detailCount + 1}`));
  } else {
    form.dataBindings.push(createDataSourceBinding(true, '主表'));
  }
  dataSourceState.activeIndex = form.dataBindings.length - 1;
  const added = form.dataBindings[dataSourceState.activeIndex];
  if (added?.dataSourceType) {
    loadDataSourceObjectsFor(added.dataSourceType);
  }
}

// 移除指定数据绑定：删除主表时把剩余第一条提升为主表并清空所有表体关联字段，保持“最多一张主表”
function removeDataSourceBinding(index) {
  const removed = form.dataBindings.splice(index, 1)[0];
  if (removed?.isMaster && form.dataBindings.length > 0) {
    const promoted = form.dataBindings[0];
    promoted.isMaster = true;
    promoted.masterField = undefined;
    promoted.detailField = undefined;
    for (const item of form.dataBindings) {
      if (!item.isMaster) {
        item.masterField = undefined;
        item.detailField = undefined;
      }
    }
  }
  dataSourceState.activeIndex = Math.max(0, Math.min(dataSourceState.activeIndex, form.dataBindings.length - 1));
}

// 选中绑定卡片并切换到对应字段预览；若字段尚未加载则补加载
function selectDataSourceBinding(index) {
  dataSourceState.activeIndex = index;
  const binding = form.dataBindings[index];
  if (binding?.dataSourceType) {
    loadDataSourceObjectsFor(binding.dataSourceType);
  }
  if (binding?.dataSourceType && binding?.dataSourceName && !binding._fieldsLoaded) {
    loadBindingFields(binding);
  }
}

// 加载指定类型的数据源对象清单并缓存，避免同类型绑定重复请求
async function loadDataSourceObjectsFor(type) {
  if (!type) return;
  const cached = dataSourceState.objectCache[type];
  if ((cached && cached.length > 0) || dataSourceState.loadingTypes[type]) return;
  dataSourceState.loadingTypes[type] = true;
  try {
    dataSourceState.objectCache[type] = (await getMenuDataSources(type)) || [];
  } catch {
    // 错误提示由请求拦截器处理，保留空列表等待用户重试
    dataSourceState.objectCache[type] = [];
  } finally {
    dataSourceState.loadingTypes[type] = false;
  }
}

// 加载指定绑定的字段元数据并缓存到绑定的 _fields，供字段预览与表体关联字段下拉使用
async function loadBindingFields(binding) {
  if (!binding?.dataSourceType || !binding?.dataSourceName) {
    if (binding) {
      binding._fields = [];
      binding._fieldsLoaded = false;
    }
    return;
  }
  dataSourceState.fieldsLoading = true;
  try {
    binding._fields = (await getMenuDataSourceFields(binding.dataSourceType, binding.dataSourceName)) || [];
    binding._fieldsLoaded = true;
    if (!binding.isMaster) {
      // 数据源变化后若原表体关联字段已不存在则清空，提示用户重新选择。
      const fieldNames = new Set(binding._fields.map((item) => item.name.toLowerCase()));
      if (binding.detailField && !fieldNames.has(String(binding.detailField).toLowerCase())) {
        binding.detailField = undefined;
      }
    }
  } catch {
    binding._fields = [];
    binding._fieldsLoaded = false;
  } finally {
    dataSourceState.fieldsLoading = false;
  }
}

// 绑定数据源类型切换：清空对象与字段缓存，主表类型变化时清空所有表体关联字段
function onBindingTypeChange(binding, value) {
  binding.dataSourceType = value || undefined;
  binding.dataSourceName = undefined;
  binding.masterField = binding.isMaster ? undefined : binding.masterField;
  binding.detailField = undefined;
  binding._fields = [];
  binding._fieldsLoaded = false;
  if (binding.isMaster) {
    for (const item of form.dataBindings) {
      if (!item.isMaster) {
        item.masterField = undefined;
        item.detailField = undefined;
      }
    }
  }
  loadDataSourceObjectsFor(value);
}

// 绑定数据源对象切换：重新加载字段；主表来源变化时清空表体关联字段避免脏引用
function onBindingNameChange(binding, value) {
  binding.dataSourceName = value || undefined;
  if (binding.isMaster) {
    for (const item of form.dataBindings) {
      if (!item.isMaster) {
        item.masterField = undefined;
        item.detailField = undefined;
      }
    }
  } else {
    binding.detailField = undefined;
  }
  binding._fields = [];
  binding._fieldsLoaded = false;
  if (value) {
    loadBindingFields(binding);
  }
}

// 打开数据绑定标签页时按需加载各绑定的可选对象清单与字段元数据，并保持字段预览索引有效
async function ensureDataSourceLoaded() {
  if (!form.dataBindings.length) {
    dataSourceState.activeIndex = 0;
    return;
  }
  dataSourceState.activeIndex = Math.max(0, Math.min(dataSourceState.activeIndex, form.dataBindings.length - 1));
  await Promise.all(
    form.dataBindings.map(async (binding) => {
      if (!binding.dataSourceType) return;
      await loadDataSourceObjectsFor(binding.dataSourceType);
      if (binding.dataSourceName && !binding._fieldsLoaded) {
        await loadBindingFields(binding);
      }
    }),
  );
}

// 监听弹窗与标签页切换：进入编码规则页或数据绑定页时按需加载对应元数据
watch(
  () => [modal.open, modal.tab, form.type],
  () => {
    if (!modal.open || form.type !== 2) return;
    if (modal.tab === 'codeRule') {
      ensureCodeRuleLoaded();
    } else if (modal.tab === 'dataBinding') {
      ensureDataSourceLoaded();
    }
  },
);

// 规则内容变化时清空旧预览结果，避免展示与当前规则不一致的示例
watch(
  () => form.codeRule,
  () => {
    codeRuleState.preview = '';
  },
);

// 页面挂载后加载菜单树
onMounted(loadData);
</script>

<style scoped>
/* 弹窗表单紧凑排布：缩短字段间距，降低弹窗整体高度 */
.menu-edit-form :deep(.ant-form-item) {
  margin-bottom: 14px;
}
.menu-edit-tabs :deep(.ant-tabs-nav) {
  margin-bottom: 16px;
}

/* 数据绑定面板：类型与对象选择位于顶部，下方展示绑定对象的字段预览表格 */
.data-binding-panel {
  display: flex;
  flex-direction: column;
  gap: 12px;
}
.data-binding-label {
  margin-bottom: 6px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
}
.data-binding-fields {
  margin-top: 4px;
}
/* 多数据源绑定卡片列表：限高滚动，点击卡片切换下方字段预览，当前卡片高亮边框 */
.data-binding-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
  max-height: 300px;
  overflow-y: auto;
  padding-right: 2px;
}
.data-binding-empty {
  padding: 20px 16px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  text-align: center;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.data-binding-card {
  padding: 8px 10px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-bg-container, #fff);
  cursor: pointer;
  transition: border-color 0.2s, box-shadow 0.2s;
}
.data-binding-card.active {
  border-color: #1677ff;
  box-shadow: 0 0 0 2px rgba(22, 119, 255, 0.08);
}
.data-binding-card-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 6px;
}
.data-binding-card-title {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px;
  font-size: 13px;
  font-weight: 600;
}
.data-binding-card-source {
  font-size: 12px;
  font-weight: 400;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.data-binding-card-actions {
  display: flex;
  flex-shrink: 0;
}
.data-binding-card-row {
  margin-top: 8px;
}
.data-binding-toolbar {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
}
.data-binding-tip {
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

/* 菜单路由路径链接：蓝色可点击样式，悬停显示下划线提示可直接打开对应功能页面 */
.menu-path-link {
  color: #1677ff;
  text-decoration: none;
  cursor: pointer;
}
.menu-path-link:hover {
  text-decoration: underline;
}

/* 排序数字展示态：默认只显示数字，悬停呈现可点击编辑提示，点击后切换为输入框 */
.menu-sort-display {
  display: inline-block;
  min-width: 36px;
  padding: 1px 6px;
  border-radius: 4px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  cursor: pointer;
  transition: background-color 0.2s, color 0.2s;
}
.menu-sort-display:hover {
  background: rgba(22, 119, 255, 0.08);
  color: #1677ff;
}

/* 页面选项开关组：横向紧凑排列显示/缓存/外链开关 */
.switch-group {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 16px;
  min-height: 32px;
}
.switch-group > span {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 13px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
}

/* 按钮权限面板：顶部说明与新增按钮，下方为紧凑表格行和限高滚动列表 */
.button-panel {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.button-panel-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.button-panel-tip {
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-empty {
  padding: 28px 16px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  text-align: center;
}
.button-empty-title {
  font-size: 13px;
  font-weight: 600;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
.button-empty-desc {
  margin-top: 4px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-grid {
  display: grid;
  grid-template-columns: minmax(110px, 1.1fr) minmax(150px, 1.4fr) minmax(150px, 1.5fr) 68px 80px minmax(90px, 0.9fr) 44px;
  gap: 8px;
  align-items: center;
}
.button-grid-header {
  padding: 0 8px 6px;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-grid-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 280px;
  overflow-y: auto;
  padding-right: 2px;
}
.button-grid-row {
  padding: 6px 8px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: var(--lx-bg-container, #fff);
}

/* 编码规则面板：顶部选择器、左右两张选择表格与规则编辑区保持统一纵向间距 */
.code-rule-panel {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.code-rule-toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 16px 24px;
}

.code-rule-toolbar-item {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}

.code-rule-label {
  flex-shrink: 0;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  font-size: 13px;
}

/* 表字段选择表格区域：左右两栏等高对齐，紧凑展示 5 行分页数据 */
.code-rule-grid {
  margin-top: 2px;
}

.code-rule-subtitle {
  margin-bottom: 8px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  font-size: 13px;
  font-weight: 600;
}

.code-rule-table-name {
  font-family: Consolas, Menlo, monospace;
  font-size: 12px;
}

/* 规则编辑区：自定义模板、快捷占位符、已选字段标签与预览结果按顺序纵向排列 */
.code-rule-editor {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}

.code-rule-editor-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.code-rule-editor-head .code-rule-subtitle {
  margin-bottom: 0;
}

.code-rule-editor-actions {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}

.code-rule-hint {
  display: flex;
  flex-direction: column;
  gap: 4px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 12px;
  line-height: 18px;
}

.code-rule-hint code {
  padding: 0 4px;
  border-radius: 3px;
  background: rgba(22, 119, 255, 0.08);
  color: #1677ff;
}

.code-rule-tags,
.code-rule-tokenbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}

.code-rule-tags .ant-tag {
  margin-inline-end: 0;
}

.code-rule-tags-label {
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
  font-size: 12px;
}

.code-rule-token {
  font-family: Consolas, Menlo, monospace;
  font-size: 12px;
}
</style>
