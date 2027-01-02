<!--
  审批流程定义管理页（approval/flow/index.vue）
  业务定位：维护审批流程模板，支持按流程名称/编码与启用状态分页查询、新增、编辑与删除（受权限码控制）。
  核心交互：新增/编辑采用图形化流程设计器（@vue-flow/core），左侧节点面板提供开始、审批、条件网关、并行网关、结束节点，
  中间画布拖拽节点与连线，右侧属性面板按选中对象配置节点属性、连线条件与流程级申请变量；
  开始节点可选择绑定的单据，审批节点支持审批模式、审批人类型、驳回规则、待办提醒、抄送与完成回调，
  保存前校验变量定义、节点审批人、条件网关分支与连线条件完整性并提交 graphJson、variableDefsJson 与兼容 nodesJson。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按名称/编码与状态筛选，新增流程按钮位于表格工具栏左侧并按权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="流程名称 / 编码"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="状态"
            allow-clear
            style="width: 120px"
            :options="statusOptions"
          />
          <a-select
            v-model:value="query.categoryId"
            placeholder="流程分类"
            allow-clear
            style="width: 140px"
            :options="categoryFilterOptions"
            data-testid="flow-category-filter"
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
        <div class="toolbar-right">
          <a-button v-if="can('approval:flow:update')" data-testid="flow-category-manage" @click="openCategoryManage">
            分类管理
          </a-button>
        </div>
      </div>

      <!-- 流程列表表格：节点列解析兼容 nodesJson 展示审批节点标签，操作列按权限显示编辑/删除 -->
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
          <a-button v-if="can('approval:flow:create')" type="primary" data-testid="flow-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增流程
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'nodes'">
            <a-space :size="4" wrap>
              <a-tag v-for="(node, index) in parseNodes(record.nodesJson)" :key="index" color="blue">
                {{ node.name }}<span v-if="node.mode === 'ratio'"> {{ Math.round((node.approveRatio || 0.6) * 100) }}%</span>
              </a-tag>
              <a-tag v-if="isGraphFlow(record)" color="orange">图形流程</a-tag>
            </a-space>
          </template>
          <template v-else-if="column.key === 'category'">
            <a-tag v-if="record.categoryId" color="cyan">{{ categoryName(record.categoryId) }}</a-tag>
            <span v-else class="muted-text">未分类</span>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-space :size="4" wrap>
              <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
              <a-tag v-if="record.publishState === 0" color="default" data-testid="flow-publish-state">草稿</a-tag>
              <a-tag v-else-if="record.publishState === 2" color="orange" data-testid="flow-publish-state">有更新未发布</a-tag>
              <a-tag v-else color="green" data-testid="flow-publish-state">已发布 v{{ record.versionNo }}</a-tag>
            </a-space>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('approval:flow:update')" type="link" size="small" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('approval:flow:update')" type="link" size="small" data-testid="flow-publish" @click="handlePublish(record)">发布</a-button>
              <a-button type="link" size="small" data-testid="flow-versions" @click="openVersions(record)">版本</a-button>
              <a-button v-if="can('approval:flow:delete')" type="link" size="small" danger @click="handleDelete(record)">{{ t('common.delete') }}</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 图形化流程设计器弹窗：接近全屏展示，三栏布局（节点面板 / 画布 / 属性与流程变量面板） -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增审批流程（图形化设计器）' : '编辑审批流程（图形化设计器）'"
      width="96vw"
      :style="{ top: '16px', paddingBottom: 0 }"
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-flow-designer-modal"
    >
      <!-- 手机端设计器提示：三栏设计器在手机端改为纵向布局，画布可正常触控操作 -->
      <a-alert
        v-if="isMobile"
        class="mobile-designer-tip"
        type="info"
        show-icon
        message="手机端设计器已切换为纵向布局，建议横屏或使用电脑进行复杂流程编排。"
      />
      <a-spin :spinning="modal.loading">
        <div class="designer-root" data-testid="flow-designer">
          <!-- 流程基础信息区：名称、编码、状态、表单类型、分类与说明 -->
          <a-form ref="formRef" :model="form" layout="vertical" class="designer-basic-form">
            <a-row :gutter="12">
              <a-col :xs="24" :sm="12" :md="7">
                <a-form-item label="流程名称" required>
                  <a-input v-model:value="form.name" :maxlength="128" placeholder="请输入流程名称" data-testid="flow-name" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :sm="12" :md="5">
                <a-form-item label="流程编码" required>
                  <a-input v-model:value="form.code" :maxlength="64" placeholder="字母、数字、下划线和短横线" data-testid="flow-code" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :sm="12" :md="4">
                <a-form-item label="状态">
                  <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :sm="12" :md="4">
                <a-form-item label="表单类型">
                  <a-select v-model:value="form.formType" :options="formTypeOptions" data-testid="flow-form-type" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :sm="12" :md="4">
                <a-form-item label="流程分类">
                  <a-select
                    v-model:value="form.categoryId"
                    allow-clear
                    placeholder="未分类"
                    :options="categoryOptions"
                    data-testid="flow-category"
                  />
                </a-form-item>
              </a-col>
              <a-col v-if="form.formType === 'custom'" :xs="24" :sm="12" :md="6">
                <a-form-item label="绑定表单">
                  <a-select
                    v-model:value="form.formId"
                    allow-clear
                    show-search
                    option-filter-prop="label"
                    placeholder="选择在线表单"
                    :options="formOptions"
                    data-testid="flow-bound-form"
                  />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :sm="24" :md="form.formType === 'custom' ? 18 : 24">
                <a-form-item label="流程说明">
                  <a-input v-model:value="form.description" :maxlength="500" placeholder="可选" />
                </a-form-item>
              </a-col>
            </a-row>
          </a-form>

          <div class="designer-body">
            <!-- 左侧节点面板：点击节点卡片在画布中添加对应节点 -->
            <aside class="designer-palette">
              <div class="panel-title">节点</div>
              <div class="palette-tip">点击节点添加到画布，拖拽节点调整位置，从节点底部圆点拖到目标节点顶部完成连线</div>
              <div class="palette-group-title">基础</div>
              <button type="button" class="palette-node palette-start" data-testid="flow-add-start" @click="addNode('start')">
                <span class="palette-icon">▶</span>
                <span><strong>开始</strong><small>流程开始节点</small></span>
              </button>
              <button type="button" class="palette-node palette-end" data-testid="flow-add-end" @click="addNode('end')">
                <span class="palette-icon">■</span>
                <span><strong>结束</strong><small>流程结束节点</small></span>
              </button>
              <div class="palette-group-title">审批节点</div>
              <button type="button" class="palette-node palette-approval" data-testid="flow-add-approval" @click="addNode('approval')">
                <span class="palette-icon">👤</span>
                <span><strong>审批节点</strong><small>人工审批节点（支持多种审批模式）</small></span>
              </button>
              <div class="palette-group-title">控制节点</div>
              <button type="button" class="palette-node palette-condition" data-testid="flow-add-condition" @click="addNode('condition')">
                <span class="palette-icon">◇</span>
                <span><strong>条件网关</strong><small>根据条件分支流转</small></span>
              </button>
              <button type="button" class="palette-node palette-parallel" data-testid="flow-add-parallel" @click="addNode('parallel')">
                <span class="palette-icon">✚</span>
                <span><strong>并行网关</strong><small>同时执行多个分支并汇聚</small></span>
              </button>
            </aside>

            <!-- 中间画布：Vue Flow 图形化设计画布与工具栏 -->
            <section class="designer-canvas-wrap">
              <div class="canvas-toolbar">
                <a-space :size="6">
                  <a-button size="small" @click="zoomOut">缩小</a-button>
                  <a-button size="small" @click="zoomIn">放大</a-button>
                  <a-button size="small" @click="fitView({ padding: 0.2 })">适应画布</a-button>
                  <a-button size="small" danger :disabled="!selectedNodeId && !selectedEdgeId" data-testid="flow-delete-selection" @click="removeSelection">
                    删除选中
                  </a-button>
                </a-space>
                <span class="canvas-hint">选中节点或连线后在右侧配置属性；选中连线可配置条件分支；点击画布空白处回到申请变量配置</span>
              </div>
              <VueFlow
                v-model:nodes="graphNodes"
                v-model:edges="graphEdges"
                class="designer-canvas"
                :min-zoom="0.3"
                :max-zoom="2"
                :default-viewport="{ x: 0, y: 0, zoom: 0.9 }"
                :delete-key-code="['Delete', 'Backspace']"
                :connection-line-style="{ stroke: '#ff5a1f', strokeWidth: 2 }"
                @connect="handleConnect"
                @node-click="handleNodeClick"
                @edge-click="handleEdgeClick"
                @pane-click="handlePaneClick"
              />
            </section>

            <!-- 右侧属性面板：未选中时显示申请变量配置；选中节点/连线时显示对应属性表单 -->
            <aside class="designer-props">
              <!-- 流程级申请变量配置 -->
              <template v-if="!selectedNode && !selectedEdge">
                <div class="props-header">
                  <div>
                    <div class="props-title">申请变量</div>
                    <div class="props-subtitle">发起申请时固定展示的输入项，条件分支只能引用这里定义的变量</div>
                  </div>
                  <a-button size="small" data-testid="flow-import-variables" @click="importVariablesFromForm">从表单导入</a-button>
                </div>
                <div class="variable-list-editor" data-testid="flow-variables">
                  <div v-if="!variables.length" class="props-empty">暂未定义申请变量，点击“新增变量”添加文本、数字、布尔或多值变量</div>
                  <div v-for="(item, index) in variables" :key="index" class="variable-card" :data-testid="`flow-variable-row-${index}`">
                    <div class="variable-card-head">
                      <span>变量 {{ index + 1 }}</span>
                      <a-button type="link" size="small" danger :data-testid="`flow-remove-variable-${index}`" @click="removeVariable(index)">{{ t('common.delete') }}</a-button>
                    </div>
                    <a-row :gutter="8">
                      <a-col :span="12">
                        <a-form-item label="变量标识" class="compact-item">
                          <a-input v-model:value="item.key" :maxlength="32" placeholder="如 days" :data-testid="`flow-variable-key-${index}`" />
                        </a-form-item>
                      </a-col>
                      <a-col :span="12">
                        <a-form-item label="中文名称" class="compact-item">
                          <a-input v-model:value="item.label" :maxlength="64" placeholder="如 请假天数" :data-testid="`flow-variable-label-${index}`" />
                        </a-form-item>
                      </a-col>
                      <a-col :span="12">
                        <a-form-item label="类型" class="compact-item">
                          <a-select
                            v-model:value="item.type"
                            :options="variableTypeOptions"
                            :data-testid="`flow-variable-type-${index}`"
                            @change="onVariableTypeChange(item)"
                          />
                        </a-form-item>
                      </a-col>
                      <a-col :span="12">
                        <a-form-item label="是否必填" class="compact-item">
                          <a-switch v-model:checked="item.required" :data-testid="`flow-variable-required-${index}`" />
                        </a-form-item>
                      </a-col>
                      <a-col v-if="item.type === 'string' || item.type === 'list'" :span="24">
                        <a-form-item label="可选项（留空则自由输入）" class="compact-item">
                          <a-select
                            v-model:value="item.options"
                            mode="tags"
                            :max-tag-count="20"
                            placeholder="输入选项后回车添加"
                            :data-testid="`flow-variable-options-${index}`"
                          />
                        </a-form-item>
                      </a-col>
                      <a-col :span="24">
                        <a-form-item label="默认值（可选）" class="compact-item">
                          <a-select
                            v-if="item.type === 'string' && item.options?.length"
                            v-model:value="item.defaultValue"
                            allow-clear
                            placeholder="不设置默认值"
                            :options="optionList(item.options)"
                            :data-testid="`flow-variable-default-${index}`"
                          />
                          <a-input
                            v-else-if="item.type === 'string'"
                            v-model:value="item.defaultValue"
                            allow-clear
                            placeholder="不设置默认值"
                            :data-testid="`flow-variable-default-${index}`"
                          />
                          <a-input-number
                            v-else-if="item.type === 'number'"
                            v-model:value="item.defaultValue"
                            placeholder="不设置默认值"
                            style="width: 100%"
                            :data-testid="`flow-variable-default-${index}`"
                          />
                          <a-select
                            v-else-if="item.type === 'boolean'"
                            v-model:value="item.defaultValue"
                            allow-clear
                            placeholder="不设置默认值"
                            :options="booleanOptions"
                            :data-testid="`flow-variable-default-${index}`"
                          />
                          <a-select
                            v-else
                            v-model:value="item.defaultValue"
                            mode="tags"
                            placeholder="不设置默认值"
                            :data-testid="`flow-variable-default-${index}`"
                          />
                        </a-form-item>
                      </a-col>
                    </a-row>
                  </div>
                </div>
                <a-button type="dashed" block data-testid="flow-add-variable" @click="addVariable">
                  <template #icon><PlusOutlined /></template>
                  新增变量
                </a-button>
              </template>

              <!-- 节点属性面板 -->
              <template v-else-if="selectedNode">
                <div class="props-header">
                  <div>
                    <div class="props-title">节点属性</div>
                    <div class="props-subtitle">{{ nodeTypeLabel(selectedNode.data.nodeType) }}</div>
                  </div>
                  <a-tag color="blue">{{ selectedNode.id }}</a-tag>
                </div>
                <div class="props-section-title">基础信息</div>
                <a-form layout="vertical" class="props-form">
                  <a-form-item label="显示名称" required>
                    <a-input
                      v-model:value="selectedNode.data.name"
                      :maxlength="128"
                      :data-testid="`flow-node-name-${selectedNode.id}`"
                      @input="syncNodeLabel(selectedNode)"
                    />
                  </a-form-item>
                  <a-form-item label="节点编码（只读）">
                    <a-input :value="selectedNode.id" disabled />
                  </a-form-item>
                  <a-form-item label="备注">
                    <a-textarea v-model:value="selectedNode.data.remark" :rows="2" :maxlength="500" placeholder="可填写节点说明或提示" />
                  </a-form-item>
                </a-form>

                <!-- 开始节点：选择绑定的业务单据 -->
                <template v-if="selectedNode.data.nodeType === 'start'">
                  <div class="props-section-title">单据绑定</div>
                  <a-form layout="vertical" class="props-form">
                    <a-form-item label="开始单据类型">
                      <a-select
                        v-model:value="selectedNode.data.bizType"
                        allow-clear
                        placeholder="不绑定单据（仅手动发起）"
                        :options="docTypeOptions"
                        data-testid="flow-start-biz-type"
                        @change="handleStartBizTypeChange"
                      />
                    </a-form-item>
                    <a-form-item v-if="selectedNode.data.bizType === 'form_data'" label="具体在线表单">
                      <a-select
                        v-model:value="selectedNode.data.formId"
                        allow-clear
                        show-search
                        option-filter-prop="label"
                        placeholder="请选择表单"
                        :options="formOptions"
                        data-testid="flow-start-form"
                        @change="syncNodeLabel(selectedNode)"
                      />
                    </a-form-item>
                    <a-form-item v-if="selectedNode.data.bizType === 'sys_menu'" label="具体系统菜单">
                      <a-select
                        v-model:value="selectedNode.data.menuId"
                        allow-clear
                        show-search
                        option-filter-prop="label"
                        placeholder="请选择菜单管理中的菜单"
                        :options="docMenuOptions"
                        data-testid="flow-start-menu-doc"
                        @change="syncNodeLabel(selectedNode)"
                      />
                    </a-form-item>
                    <div class="props-hint">开始节点选择单据后，该流程可在“单据流程”页面按租户绑定到具体单据；也可在审批中心手动发起。</div>
                  </a-form>
                </template>

                <!-- 审批节点：基础信息 / 抄送配置 / 审批完成回调 -->
                <template v-if="selectedNode.data.nodeType === 'approval'">
                  <a-tabs v-model:activeKey="nodeTabKey" size="small" class="props-tabs">
                    <a-tab-pane key="basic" tab="基础信息">
                      <a-form layout="vertical" class="props-form">
                        <a-form-item label="审批模式">
                          <a-select v-model:value="selectedNode.data.approveMode" :options="approveModeOptions" data-testid="flow-node-approve-mode" />
                        </a-form-item>
                        <a-form-item v-if="selectedNode.data.approveMode === 'ratio'" label="通过比例（0-1）">
                          <a-input-number v-model:value="selectedNode.data.approveRatio" :min="0.01" :max="1" :step="0.05" style="width: 100%" />
                        </a-form-item>
                        <a-form-item label="审批人类型">
                          <a-select v-model:value="selectedNode.data.assigneeType" :options="assigneeTypeOptions" data-testid="flow-node-assignee-type" />
                        </a-form-item>
                        <a-form-item v-if="selectedNode.data.assigneeType === 'member'" label="审批成员" required>
                          <a-select
                            v-model:value="selectedNode.data.assigneeIds"
                            mode="multiple"
                            option-filter-prop="label"
                            show-search
                            placeholder="请选择审批成员"
                            :options="userOptions"
                            data-testid="flow-node-assignee-ids"
                          />
                        </a-form-item>
                        <a-form-item v-else-if="selectedNode.data.assigneeType === 'role'" label="审批角色" required>
                          <a-select
                            v-model:value="selectedNode.data.roleCodes"
                            mode="multiple"
                            option-filter-prop="label"
                            show-search
                            placeholder="请选择审批角色"
                            :options="roleOptions"
                            data-testid="flow-node-role-codes"
                          />
                        </a-form-item>
                        <a-form-item v-else-if="selectedNode.data.assigneeType === 'form_variable'" label="审批人变量" required>
                          <a-select
                            v-model:value="selectedNode.data.assigneeVariable"
                            placeholder="选择申请变量（值为用户主键/账号/姓名）"
                            :options="conditionFieldOptions"
                            allow-clear
                            data-testid="flow-node-assignee-variable"
                          />
                        </a-form-item>
                        <div v-else-if="selectedNode.data.assigneeType === 'initiator'" class="props-hint">由发起人本人审批（自审），无需选择成员或角色。</div>
                        <div v-else-if="selectedNode.data.assigneeType === 'dept_leader'" class="props-hint">按发起人所属机构的负责人（负责人字段匹配用户主键、账号或姓名）解析审批人。</div>
                        <div v-else-if="selectedNode.data.assigneeType === 'initiator_superior'" class="props-hint">从发起人所属机构开始沿父机构向上查找负责人，并跳过发起人本人。</div>
                        <div v-else-if="selectedNode.data.assigneeType === 'initiator_select'" class="props-hint">由发起人在发起申请时从有效用户中选择本节点的审批人。</div>
                        <a-form-item label="依次审批">
                          <a-switch v-model:checked="selectedNode.data.sequential" data-testid="flow-node-sequential" />
                          <span class="props-inline-hint">开启后多人审批按顺序逐个生成待办</span>
                        </a-form-item>
                        <a-form-item label="无审批人策略">
                          <a-select
                            v-model:value="selectedNode.data.noApproverPolicy"
                            :options="noApproverPolicyOptions"
                            data-testid="flow-node-no-approver-policy"
                          />
                        </a-form-item>
                        <a-form-item v-if="selectedNode.data.noApproverPolicy === 'assign_user'" label="兜底审批人" required>
                          <a-select
                            v-model:value="selectedNode.data.noApproverUserId"
                            show-search
                            option-filter-prop="label"
                            placeholder="选择无审批人时的兜底审批人"
                            :options="userOptions"
                            data-testid="flow-node-no-approver-user"
                          />
                        </a-form-item>
                        <a-form-item label="驳回规则">
                          <a-select v-model:value="selectedNode.data.rejectRule" :options="rejectRuleOptions" />
                        </a-form-item>
                        <a-form-item label="待办提醒">
                          <a-checkbox-group v-model:value="selectedNode.data.notifyChannels" :options="notifyChannelOptions" />
                        </a-form-item>
                        <a-form-item label="超时处理">
                          <a-select v-model:value="selectedNode.data.timeoutAction" :options="timeoutActionOptions" data-testid="flow-node-timeout-action" />
                        </a-form-item>
                        <a-form-item v-if="selectedNode.data.timeoutAction && selectedNode.data.timeoutAction !== 'none'" label="超时时间（小时）" required>
                          <a-input-number
                            v-model:value="selectedNode.data.timeoutHours"
                            :min="0.01"
                            :max="720"
                            :step="1"
                            placeholder="超过该时长触发超时处理"
                            style="width: 100%"
                            data-testid="flow-node-timeout-hours"
                          />
                        </a-form-item>
                      </a-form>
                    </a-tab-pane>
                    <a-tab-pane key="fields" tab="字段权限">
                      <a-alert
                        type="info"
                        show-icon
                        class="tab-alert"
                        message="配置当前节点审批人查看申请变量时的字段权限：隐藏字段不返回给该节点审批人，只读字段展示只读标记；申请人、超级管理员不受限制。"
                      />
                      <div v-if="!(selectedNode.data.fieldPermissions || []).length" class="props-empty">暂未配置字段权限，审批人可查看全部申请变量</div>
                      <div v-for="(perm, permIndex) in selectedNode.data.fieldPermissions || []" :key="permIndex" class="condition-row perm-row">
                        <a-select
                          v-model:value="perm.field"
                          placeholder="选择变量字段"
                          :options="conditionFieldOptions"
                          :data-testid="`flow-field-perm-field-${permIndex}`"
                        />
                        <a-select
                          v-model:value="perm.access"
                          :options="fieldPermissionOptions"
                          :data-testid="`flow-field-perm-access-${permIndex}`"
                        />
                        <a-button type="link" size="small" danger @click="selectedNode.data.fieldPermissions.splice(permIndex, 1)">删除</a-button>
                      </div>
                      <a-button
                        type="dashed"
                        block
                        size="small"
                        data-testid="flow-add-field-permission"
                        @click="addFieldPermission"
                      >
                        <template #icon><PlusOutlined /></template>
                        添加字段权限
                      </a-button>
                    </a-tab-pane>
                    <a-tab-pane key="cc" tab="抄送配置">
                      <a-alert type="info" show-icon class="tab-alert" message="当前审批节点通过后，按下面配置给指定人员生成抄送消息，不生成审批任务，不影响流程流转。" />
                      <a-form layout="vertical" class="props-form">
                        <a-form-item label="抄送人类型">
                          <a-select v-model:value="selectedNode.data.ccType" :options="ccTypeOptions" />
                        </a-form-item>
                        <a-form-item v-if="selectedNode.data.ccType === 'member'" label="抄送成员">
                          <a-select
                            v-model:value="selectedNode.data.ccIds"
                            mode="multiple"
                            option-filter-prop="label"
                            show-search
                            placeholder="请选择抄送成员"
                            :options="userOptions"
                          />
                        </a-form-item>
                        <a-form-item v-else label="抄送角色">
                          <a-select
                            v-model:value="selectedNode.data.ccRoles"
                            mode="multiple"
                            option-filter-prop="label"
                            show-search
                            placeholder="请选择抄送角色"
                            :options="roleOptions"
                          />
                        </a-form-item>
                      </a-form>
                    </a-tab-pane>
                    <a-tab-pane key="callback" tab="审批完成回调">
                      <a-form layout="vertical" class="props-form">
                        <a-form-item label="启用回调">
                          <a-switch v-model:checked="selectedNode.data.callback.enabled" data-testid="flow-node-callback-enabled" />
                        </a-form-item>
                        <template v-if="selectedNode.data.callback.enabled">
                          <a-form-item label="请求方法">
                            <a-select v-model:value="selectedNode.data.callback.method" :options="callbackMethodOptions" />
                          </a-form-item>
                          <a-form-item label="接口地址" required>
                            <a-input v-model:value="selectedNode.data.callback.url" :maxlength="500" placeholder="如 /api/xxx 或 http://example.com/api/xxx" />
                          </a-form-item>
                          <a-form-item label="请求头（每行 Key: Value）">
                            <a-textarea v-model:value="selectedNode.data.callback.headers" :rows="3" :maxlength="2000" placeholder="Content-Type: application/json" />
                          </a-form-item>
                          <a-form-item label="请求体（支持 ${变量} 替换）">
                            <a-textarea v-model:value="selectedNode.data.callback.body" :rows="4" :maxlength="4000" placeholder='{"instanceId": "${instanceId}", "bizId": "${bizId}"}' />
                          </a-form-item>
                          <div class="props-hint">支持 ${instanceId}、${bizId}、${bizType}、${nodeId}、${title}、${flowName}、${applicantName} 及申请变量占位符。</div>
                        </template>
                      </a-form>
                    </a-tab-pane>
                  </a-tabs>
                </template>

                <!-- 条件网关 -->
                <template v-if="selectedNode.data.nodeType === 'condition'">
                  <a-alert type="info" show-icon class="tab-alert" message="条件网关的条件配置在出边上，而不是节点本身。请点击从该节点出发的连线，在连线属性中配置字段、运算符与比较值；未配置条件的连线作为默认分支。" />
                </template>

                <!-- 并行网关 -->
                <template v-if="selectedNode.data.nodeType === 'parallel'">
                  <div class="props-section-title">并行配置</div>
                  <a-form layout="vertical" class="props-form">
                    <a-form-item label="并行组编号">
                      <a-input-number v-model:value="selectedNode.data.groupNo" :min="0" style="width: 100%" />
                    </a-form-item>
                    <a-form-item label="并行策略">
                      <a-select v-model:value="selectedNode.data.parallelStrategy" :options="parallelStrategyOptions" />
                    </a-form-item>
                  </a-form>
                </template>

                <!-- 结束节点 -->
                <template v-if="selectedNode.data.nodeType === 'end'">
                  <div class="props-section-title">结束配置</div>
                  <a-form layout="vertical" class="props-form">
                    <a-form-item label="结束策略">
                      <a-select v-model:value="selectedNode.data.endStrategy" :options="endStrategyOptions" />
                    </a-form-item>
                  </a-form>
                </template>
              </template>

              <!-- 连线属性面板：连线名称与多条件配置 -->
              <template v-else-if="selectedEdge">
                <div class="props-header">
                  <div>
                    <div class="props-title">连线属性</div>
                    <div class="props-subtitle">{{ selectedEdge.id }}</div>
                  </div>
                  <a-tag color="orange">连线</a-tag>
                </div>
                <div class="props-section-title">基础信息</div>
                <a-form layout="vertical" class="props-form">
                  <a-form-item label="连线名称">
                    <a-input v-model:value="selectedEdge.label" :maxlength="128" placeholder="显示在连线上的名称" data-testid="flow-edge-name" />
                  </a-form-item>
                </a-form>
                <div class="props-section-title">条件配置</div>
                <a-alert
                  v-if="!variableDefsForConditions.length"
                  type="warning"
                  show-icon
                  class="tab-alert"
                  message="当前流程尚未定义申请变量，条件分支字段只能从申请变量中选择。请点击画布空白处先配置申请变量。"
                />
                <div v-else-if="!selectedEdge.data.condition.conditions.length" class="props-hint">未配置条件：作为默认连线（条件网关无命中分支时走该连线，或普通节点直接流转）。</div>
                <div v-for="(rule, ruleIndex) in selectedEdge.data.condition.conditions" :key="ruleIndex" class="condition-row">
                  <a-select
                    v-model:value="rule.field"
                    placeholder="选择字段"
                    :options="conditionFieldOptions"
                    :data-testid="`flow-condition-field-${ruleIndex}`"
                    @change="handleConditionFieldChange(rule)"
                  />
                  <a-select
                    v-model:value="rule.operator"
                    placeholder="运算符"
                    :options="operatorsForRule(rule)"
                    :data-testid="`flow-condition-operator-${ruleIndex}`"
                    @change="handleConditionOperatorChange(rule)"
                  />
                  <a-select
                    v-if="rule.operator === 'in'"
                    v-model:value="rule.value"
                    mode="tags"
                    placeholder="输入多个值后回车"
                    :data-testid="`flow-condition-value-${ruleIndex}`"
                  />
                  <a-input-number
                    v-else-if="conditionValueType(rule) === 'number'"
                    v-model:value="rule.value"
                    placeholder="比较值"
                    style="width: 100%"
                    :data-testid="`flow-condition-value-${ruleIndex}`"
                  />
                  <a-select
                    v-else-if="conditionValueType(rule) === 'boolean'"
                    v-model:value="rule.value"
                    placeholder="比较值"
                    :options="booleanOptions"
                    :data-testid="`flow-condition-value-${ruleIndex}`"
                  />
                  <a-input
                    v-else
                    v-model:value="rule.value"
                    placeholder="比较值"
                    :data-testid="`flow-condition-value-${ruleIndex}`"
                  />
                  <a-button type="link" size="small" danger :data-testid="`flow-remove-condition-${ruleIndex}`" @click="removeConditionRule(ruleIndex)">
                    {{ t('common.delete') }}
                  </a-button>
                </div>
                <a-button type="dashed" block size="small" data-testid="flow-add-condition-rule" @click="addConditionRule">
                  <template #icon><PlusOutlined /></template>
                  添加条件
                </a-button>
              </template>
            </aside>
          </div>

          <!-- 底部操作栏：取消、保存草稿与保存并发布 -->
          <div class="designer-footer">
            <span class="footer-tip">保存草稿仅保存工作副本不发布；保存并发布后生效，在途审批仍按发起时固定的历史版本流转。</span>
            <a-space>
              <a-button @click="modal.open = false">{{ t('common.cancel') }}</a-button>
              <a-button :loading="modal.saving" data-testid="flow-save-draft" @click="handleSave(true)">保存草稿</a-button>
              <a-button type="primary" :loading="modal.saving" data-testid="flow-save" @click="handleSave(false)">保存并发布</a-button>
            </a-space>
          </div>
        </div>
      </a-spin>
    </a-modal>

    <!-- 版本记录弹窗：展示流程发布历史并支持查看历史快照与回滚 -->
    <a-modal
      v-model:open="versions.open"
      :title="`版本记录 - ${versions.flowName || ''}`"
      :width="isMobile ? '94%' : 860"
      :footer="null"
      destroy-on-close
    >
      <app-data-table
        row-key="versionNo"
        :columns="versionColumns"
        :data-source="versions.rows"
        :loading="versions.loading"
        :pagination="false"
        data-testid="flow-version-table"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'versionNo'">
            <a-tag color="blue">v{{ record.versionNo }}</a-tag>
            <a-tag v-if="record.isCurrent === 1" color="green">当前</a-tag>
          </template>
          <template v-else-if="column.key === 'publishTime'">{{ formatTime(record.publishTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button type="link" size="small" @click="viewVersion(record)">查看</a-button>
              <a-button
                v-if="can('approval:flow:update') && record.isCurrent !== 1"
                type="link"
                size="small"
                danger
                data-testid="flow-rollback"
                @click="handleRollback(record)"
              >
                回滚
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-modal>

    <!-- 历史版本快照预览弹窗 -->
    <a-modal
      v-model:open="versionPreview.open"
      :title="`版本快照 v${versionPreview.data?.versionNo || ''}`"
      :width="isMobile ? '94%' : 760"
      :footer="null"
      destroy-on-close
    >
      <template v-if="versionPreview.data">
        <a-descriptions :column="1" size="small" bordered>
          <a-descriptions-item label="版本">v{{ versionPreview.data.versionNo }}</a-descriptions-item>
          <a-descriptions-item label="名称">{{ versionPreview.data.name }}</a-descriptions-item>
          <a-descriptions-item label="编码">{{ versionPreview.data.code }}</a-descriptions-item>
          <a-descriptions-item label="发布人">{{ versionPreview.data.publishBy }}</a-descriptions-item>
          <a-descriptions-item label="发布时间">{{ formatTime(versionPreview.data.publishTime) }}</a-descriptions-item>
          <a-descriptions-item label="变更说明">{{ versionPreview.data.changeNote || '-' }}</a-descriptions-item>
        </a-descriptions>
        <h4 class="detail-title">图拓扑快照</h4>
        <pre class="version-json">{{ versionPreview.data.graphJson }}</pre>
        <h4 class="detail-title">申请变量定义</h4>
        <pre class="version-json">{{ versionPreview.data.variableDefsJson }}</pre>
      </template>
    </a-modal>

    <!-- 流程分类管理弹窗：维护分类名称、编码、排序、状态、可见角色范围与说明 -->
    <a-modal
      v-model:open="categoryManage.open"
      title="流程分类管理"
      :width="isMobile ? '94%' : 860"
      :footer="null"
      destroy-on-close
    >
      <div class="toolbar">
        <a-button type="primary" data-testid="category-add" @click="editCategory(null)">新增分类</a-button>
      </div>
      <app-data-table
        row-key="id"
        :columns="categoryColumns"
        :data-source="categoryManage.rows"
        :loading="categoryManage.loading"
        :pagination="false"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'roleCodes'">
            <a-space :size="4" wrap>
              <a-tag v-if="!record.roleCodes?.length" color="default">全部用户</a-tag>
              <a-tag v-for="code in record.roleCodes || []" :key="code" color="blue">{{ code }}</a-tag>
            </a-space>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('approval:flow:update')" type="link" size="small" @click="editCategory(record)">编辑</a-button>
              <a-button v-if="can('approval:flow:delete')" type="link" size="small" danger @click="handleDeleteCategory(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
      <template v-if="categoryForm.open">
        <a-divider orientation="left">{{ categoryForm.editingId ? '编辑分类' : '新增分类' }}</a-divider>
        <a-form layout="vertical" class="category-form" data-testid="category-form">
          <a-row :gutter="12">
            <a-col :xs="24" :sm="12" :md="8">
              <a-form-item label="分类名称" required>
                <a-input v-model:value="categoryForm.name" :maxlength="64" data-testid="category-name" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8">
              <a-form-item label="分类编码" required>
                <a-input v-model:value="categoryForm.code" :maxlength="64" data-testid="category-code" />
              </a-form-item>
            </a-col>
            <a-col :xs="12" :sm="6" :md="4">
              <a-form-item label="排序">
                <a-input-number v-model:value="categoryForm.sortNo" style="width: 100%" />
              </a-form-item>
            </a-col>
            <a-col :xs="12" :sm="6" :md="4">
              <a-form-item label="状态">
                <a-select v-model:value="categoryForm.status" :options="statusOptions" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="24" :md="24">
              <a-form-item label="可见角色（留空表示全部用户可见）">
                <a-select
                  v-model:value="categoryForm.roleCodes"
                  mode="multiple"
                  option-filter-prop="label"
                  show-search
                  placeholder="选择允许看到该分类下流程的角色"
                  :options="roleOptions"
                  data-testid="category-roles"
                />
              </a-form-item>
            </a-col>
            <a-col :span="24">
              <a-form-item label="分类说明">
                <a-input v-model:value="categoryForm.remark" :maxlength="500" />
              </a-form-item>
            </a-col>
          </a-row>
          <a-space>
            <a-button type="primary" :loading="categoryForm.saving" data-testid="category-save" @click="saveCategory">保存分类</a-button>
            <a-button @click="categoryForm.open = false">取消</a-button>
          </a-space>
        </a-form>
      </template>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, nextTick, onMounted, reactive, ref } from 'vue';
import { useIsMobile } from '../../../composables/useResponsive';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { MarkerType, VueFlow, useVueFlow } from '@vue-flow/core';
import '@vue-flow/core/dist/style.css';
import '@vue-flow/core/dist/theme-default.css';
import {
  createApprovalCategory,
  createApprovalFlow,
  deleteApprovalCategory,
  deleteApprovalFlow,
  getApprovalCategories,
  getApprovalFlow,
  getApprovalFlowVersions,
  getApprovalFlows,
  getDocApprovalFlowOptions,
  publishApprovalFlow,
  rollbackApprovalFlow,
  updateApprovalCategory,
  updateApprovalFlow,
} from '../../../api/approval';
import { getForms, getForm } from '../../../api/forms';
import { getRoles, getUsers } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 用户 store：用于校验新增/编辑/删除流程按钮的权限码。
const userStore = useUserStore();
// 权限判断辅助函数：传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);

// 流程列表查询中的加载标记，控制表格 loading。
const loading = ref(false);
// 是否手机视口（≤768px）：用于手机端全屏展示设计器弹窗并切换为纵向布局提示。
const isMobile = useIsMobile();
// 当前页流程记录列表，nodesJson 字段保存节点定义 JSON 字符串，graphJson 保存图形化拓扑。
const rows = ref([]);
// 流程列表筛选条件：keyword 匹配流程名称/编码，status 为启用状态（1 启用/0 停用），categoryId 为流程分类筛选。
const query = reactive({ keyword: '', status: undefined, categoryId: undefined });
// 流程分类列表：用于列表筛选、设计器分类选择与分类管理弹窗。
const categories = ref([]);
// 分类下拉选项：分类主键映射为“名称（编码）”。
const categoryOptions = computed(() => categories.value.map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })));
// 列表筛选分类选项：仅显示名称，避免筛选框过宽。
const categoryFilterOptions = computed(() => categories.value.map((item) => ({ value: item.id, label: item.name })));
// 流程表单类型选项：空白流程/自定义表单/业务表单。
const formTypeOptions = [
  { value: 'blank', label: '空白流程' },
  { value: 'custom', label: '自定义表单' },
  { value: 'business', label: '业务表单' },
];
// 流程列表分页配置：维护当前页、每页条数与总条数，支持切换每页条数。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 流程启用状态选项：1 启用、0 停用，同时用于筛选下拉与弹窗单选按钮组。
const statusOptions = useDictOptions('approval_flow_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });

// 流程列表表格列定义：名称、编码、分类、说明、节点标签、发布与启停状态、创建时间与固定操作列。
const columns = [
  { title: '流程名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '流程编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '分类', key: 'category', width: 100 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '节点', key: 'nodes', width: 260 },
  { title: t('common.status'), key: 'status', width: 170 },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: t('common.actions'), key: 'actions', width: 250, fixed: 'right' },
];
// 版本记录表格列：版本号、名称、变更说明、发布人、发布时间与操作列。
const versionColumns = [
  { title: '版本', key: 'versionNo', width: 110 },
  { title: '流程名称', dataIndex: 'name', key: 'name', width: 160, ellipsis: true },
  { title: '变更说明', dataIndex: 'changeNote', key: 'changeNote', ellipsis: true },
  { title: '发布人', dataIndex: 'publishBy', key: 'publishBy', width: 100 },
  { title: '发布时间', key: 'publishTime', width: 160 },
  { title: t('common.actions'), key: 'actions', width: 130, fixed: 'right' },
];
// 分类管理表格列：名称、编码、排序、状态、可见角色与操作列。
const categoryColumns = [
  { title: '分类名称', dataIndex: 'name', key: 'name', width: 140 },
  { title: '分类编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '排序', dataIndex: 'sortNo', key: 'sortNo', width: 70 },
  { title: t('common.status'), key: 'status', width: 80 },
  { title: '可见角色', key: 'roleCodes' },
  { title: t('common.actions'), key: 'actions', width: 120, fixed: 'right' },
];

// 选项常量：变量类型、审批模式、审批人类型、驳回规则、提醒渠道、抄送类型、回调方法、并行/结束策略。
const variableTypeOptions = [
  { value: 'string', label: '文本' },
  { value: 'number', label: '数字' },
  { value: 'boolean', label: '布尔' },
  { value: 'list', label: '多值' },
];
const approveModeOptions = [
  { value: 'single', label: '单人审批' },
  { value: 'any', label: '或签（任一通过）' },
  { value: 'all', label: '会签（全部通过）' },
  { value: 'ratio', label: '比例通过' },
];
const assigneeTypeOptions = [
  { value: 'member', label: '指定成员' },
  { value: 'role', label: '指定角色' },
  { value: 'initiator', label: '发起人本人' },
  { value: 'dept_leader', label: '部门主管' },
  { value: 'initiator_superior', label: '发起人上级' },
  { value: 'form_variable', label: '表单变量' },
  { value: 'initiator_select', label: '发起人自选' },
];
// 无审批人全局策略选项：自动通过或指定兜底审批人处理。
const noApproverPolicyOptions = [
  { value: 'auto_approve', label: '自动通过' },
  { value: 'assign_user', label: '指定人处理' },
];
const rejectRuleOptions = [{ value: 'terminate', label: '终止流程' }];
// 审批节点超时处理动作选项：不处理/仅提醒/自动通过/自动驳回。
const timeoutActionOptions = [
  { value: 'none', label: '不处理' },
  { value: 'remind', label: '仅提醒' },
  { value: 'auto_approve', label: '自动通过' },
  { value: 'auto_reject', label: '自动驳回' },
];
// 审批节点字段级权限选项：隐藏字段值或只读展示。
const fieldPermissionOptions = [
  { value: 'readonly', label: '只读' },
  { value: 'hidden', label: '隐藏' },
];
const notifyChannelOptions = [
  { value: 'site', label: '站内信' },
  { value: 'sms', label: '短信' },
  { value: 'email', label: '邮件' },
];
const ccTypeOptions = [
  { value: 'member', label: '指定成员' },
  { value: 'role', label: '指定角色' },
];
const callbackMethodOptions = ['POST', 'GET', 'PUT', 'DELETE'].map((item) => ({ value: item, label: item }));
const parallelStrategyOptions = [{ value: 'all', label: '全部完成汇聚' }];
const endStrategyOptions = [{ value: 'auto', label: '自动结束' }];
const booleanOptions = [
  { value: true, label: '是' },
  { value: false, label: '否' },
];
const operatorOptions = [
  { value: 'eq', label: '等于' },
  { value: 'ne', label: '不等于' },
  { value: 'gt', label: '大于' },
  { value: 'gte', label: '大于等于' },
  { value: 'lt', label: '小于' },
  { value: 'lte', label: '小于等于' },
  { value: 'contains', label: '包含' },
  { value: 'in', label: '属于' },
];
const nodeTypeLabels = {
  start: '开始节点',
  approval: '审批节点',
  condition: '条件网关',
  parallel: '并行网关',
  end: '结束节点',
};
const nodeIcons = { start: '▶', approval: '👤', condition: '◇', parallel: '✚', end: '■' };

// 新增/编辑弹窗状态：open 控制显隐，loading 加载详情，saving 保存中，mode 区分 create/edit，editingId 记录编辑流程主键。
const modal = reactive({ open: false, loading: false, saving: false, mode: 'create', editingId: null });
// 流程基础信息表单数据：新增分类、表单类型等产品化字段。
const form = reactive({ name: '', code: '', description: '', status: 1, categoryId: undefined, formType: 'blank', formId: undefined });
// 版本记录弹窗状态：open 控制显隐，flowId/flowName 标识当前流程，rows 为版本历史。
const versions = reactive({ open: false, loading: false, flowId: null, flowName: '', rows: [] });
// 历史版本快照预览弹窗状态。
const versionPreview = reactive({ open: false, data: null });
// 流程分类管理弹窗状态：列表数据与加载标记。
const categoryManage = reactive({ open: false, loading: false, rows: [] });
// 分类编辑表单状态：editingId 为空表示新增，否则为编辑分类主键。
const categoryForm = reactive({ open: false, saving: false, editingId: null, name: '', code: '', sortNo: 0, status: 1, roleCodes: [], remark: '' });
// 基础信息表单引用（预留校验入口）。
const formRef = ref(null);
// 设计器用户选项、角色选项、单据流程页面选项（租户/单据类型/在线表单/审批流程/菜单）。
const userOptions = ref([]);
const roleOptions = ref([]);
const designerOptions = reactive({ canSelectTenant: false, currentTenantId: 1, docTypes: [], forms: [], flows: [], menus: [] });
// 图形化流程节点与连线（直接绑定 Vue Flow 的 v-model:nodes / v-model:edges）。
const graphNodes = ref([]);
const graphEdges = ref([]);
// 流程级申请变量编辑行列表。
const variables = ref([]);
// 当前选中的节点/连线主键与审批节点属性页签。
const selectedNodeId = ref(null);
const selectedEdgeId = ref(null);
const nodeTabKey = ref('basic');
// Vue Flow 画布实例方法：缩放与适应画布。
const { zoomIn, zoomOut, fitView } = useVueFlow();

// 解析兼容节点 JSON 用于列表节点标签展示（历史线性流程用）。
function parseNodes(nodesJson) {
  if (typeof nodesJson !== 'string' || !nodesJson.trim()) return [];
  try {
    const parsed = JSON.parse(nodesJson);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}
// 判断流程是否为图形化流程：graphJson 含 nodes 数组时视为图流程。
function isGraphFlow(record) {
  if (typeof record?.graphJson !== 'string' || !record.graphJson.trim() || record.graphJson.trim() === '{}') return false;
  try {
    const parsed = JSON.parse(record.graphJson);
    return Array.isArray(parsed?.nodes) && parsed.nodes.length > 0;
  } catch {
    return false;
  }
}
// 安全解析 JSON 文本，失败返回兜底值。
function safeParseJson(text, fallback) {
  if (typeof text !== 'string' || !text.trim() || text.trim() === '{}' || text.trim() === '[]') return fallback;
  try {
    return JSON.parse(text);
  } catch {
    return fallback;
  }
}
// 节点类型中文名称。
function nodeTypeLabel(type) {
  return nodeTypeLabels[type] || '节点';
}
// 选项数组转换：字符串数组转为 a-select 选项。
function optionList(list) {
  return (list || []).map((item) => ({ value: item, label: item }));
}
// 单据类型下拉选项。
const docTypeOptions = computed(() => (designerOptions.docTypes || []).map((item) => ({ value: item.bizType, label: item.label })));
// 在线表单下拉选项。
const formOptions = computed(() => (designerOptions.forms || []).map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })));
// 系统菜单下拉选项：来自菜单管理中的全部未删除页面菜单。
const docMenuOptions = computed(() => (designerOptions.docMenus || []).map((item) => ({ value: item.id, label: `${item.name}${item.path ? `（${item.path}）` : ''}` })));

// 加载流程列表数据：结合分页、关键字与状态筛选。
async function loadData() {
  loading.value = true;
  try {
    const data = await getApprovalFlows({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword.trim() || undefined,
      status: query.status,
      categoryId: query.categoryId,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}
// 加载流程分类列表：同时刷新分类筛选、设计器分类下拉与分类管理表格数据。
async function loadCategories() {
  try {
    categories.value = (await getApprovalCategories()) || [];
  } catch {
    categories.value = [];
  }
  categoryManage.rows = categories.value;
}
// 将分类主键转换为分类名称，未命中时显示“未分类”。
function categoryName(id) {
  return categories.value.find((item) => item.id === id)?.name || '未分类';
}
// 查询按钮：回到第一页重新加载。
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置按钮：清空筛选条件并重新加载。
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  query.categoryId = undefined;
  pagination.current = 1;
  loadData();
}
// 表格分页变化：同步页码与每页条数后重新加载。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 删除流程：二次确认后调用删除接口并刷新列表。
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除流程「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteApprovalFlow(record.id);
      message.success('删除成功');
      loadData();
    },
  });
}

// 加载设计器依赖的用户、角色与单据流程选项：失败时保持空选项，避免阻断设计器打开。
async function loadDesignerOptions() {
  try {
    const [optionData, users] = await Promise.all([
      getDocApprovalFlowOptions(),
      getUsers({ pageIndex: 1, pageSize: 500 }),
    ]);
    Object.assign(designerOptions, optionData || {});
    userOptions.value = (users?.items || []).map((item) => ({
      value: item.id,
      label: `${item.name || item.account}（${item.account}）`,
    }));
  } catch {
    // 选项加载失败时保留空列表。
  }
  try {
    const roles = await getRoles({ pageIndex: 1, pageSize: 200 });
    roleOptions.value = (roles?.items || []).map((item) => ({
      value: item.code,
      label: `${item.name}（${item.code}）`,
    }));
  } catch {
    roleOptions.value = [];
  }
}

// 创建节点默认扩展属性：按节点类型填充默认值，保证属性面板控件始终有合法绑定。
function createNodeData(nodeType, name) {
  return {
    nodeType,
    name,
    bizType: undefined,
    formId: undefined,
    menuId: undefined,
    approveMode: 'single',
    approveRatio: 0.6,
    assigneeType: 'member',
    assigneeIds: [],
    roleCodes: [],
    assigneeVariable: undefined,
    sequential: false,
    noApproverPolicy: 'auto_approve',
    noApproverUserId: undefined,
    rejectRule: 'terminate',
    notifyChannels: ['site'],
    timeoutAction: 'none',
    timeoutHours: undefined,
    fieldPermissions: [],
    ccType: 'member',
    ccIds: [],
    ccRoles: [],
    callback: { enabled: false, method: 'POST', url: '', headers: '', body: '' },
    endStrategy: 'auto',
    parallelStrategy: 'all',
    groupNo: 1,
    remark: '',
  };
}
// 规范化回调对象：兼容历史或缺失字段，避免属性面板读取 undefined 报错。
function normalizeCallback(raw) {
  return {
    enabled: !!raw?.enabled,
    method: raw?.method || 'POST',
    url: raw?.url || '',
    headers: raw?.headers || '',
    body: raw?.body || '',
  };
}
// 计算节点显示标签：前缀图标 + 名称 + 关键配置摘要，供 Vue Flow 默认节点渲染。
function formatNodeLabel(node) {
  const data = node.data || {};
  const icon = nodeIcons[data.nodeType] || '●';
  let suffix = '';
  if (data.nodeType === 'approval') {
    const modeLabel = data.approveMode === 'all' ? '会签' : data.approveMode === 'ratio' ? `比例${Math.round((data.approveRatio || 0.6) * 100)}%` : data.approveMode === 'any' ? '或签' : '单人审批';
    const assigneeLabelMap = {
      role: '指定角色',
      initiator: '发起人',
      dept_leader: '部门主管',
      initiator_superior: '发起人上级',
      form_variable: data.assigneeVariable ? `变量：${data.assigneeVariable}` : '表单变量',
      initiator_select: '发起人自选',
    };
    const assigneeLabel = assigneeLabelMap[data.assigneeType] || `成员${data.assigneeIds?.length ? ' ' + data.assigneeIds.length + ' 人' : '未配置'}`;
    suffix = `\n${modeLabel}${data.sequential ? ' · 依次' : ''} · ${assigneeLabel}`;
  } else if (data.nodeType === 'start' && data.bizType) {
    const docLabel = designerOptions.docTypes?.find((item) => item.bizType === data.bizType)?.label || data.bizType;
    const formLabel = data.bizType === 'form_data' ? (designerOptions.forms?.find((item) => item.id === data.formId)?.name || '未选表单') : '';
    const menuLabel = data.bizType === 'sys_menu' ? (designerOptions.docMenus?.find((item) => item.id === data.menuId)?.name || '未选菜单') : '';
    suffix = `\n单据：${docLabel}${formLabel ? ' / ' + formLabel : ''}${menuLabel ? ' / ' + menuLabel : ''}`;
  }
  return `${icon} ${data.name || nodeTypeLabel(data.nodeType)}${suffix}`;
}
// 同步节点标签：节点名称或关键配置变化后刷新画布显示文本。
function syncNodeLabel(node) {
  node.label = formatNodeLabel(node);
}
// 生成带默认数据与样式的 Vue Flow 节点对象。
function makeNode(id, nodeType, name, x, y, props = {}) {
  const data = { ...createNodeData(nodeType, name), ...props };
  if (nodeType === 'approval') data.callback = normalizeCallback(props.callback);
  const node = { id, type: 'default', position: { x, y }, data, class: `lx-node lx-node-${nodeType}` };
  node.label = formatNodeLabel(node);
  return node;
}
// 生成 Vue Flow 连线对象：携带条件组数据，箭头指向目标节点。
function makeEdge(source, target, conditions = [], name = '') {
  const id = `edge_${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
  return {
    id,
    source,
    target,
    label: name || '',
    type: 'default',
    markerEnd: MarkerType.ArrowClosed,
    data: { condition: { logic: 'and', conditions: (conditions || []).map((item) => ({ ...item })) } },
  };
}
// 添加节点到画布：按现有节点数量错开摆放并自动选中，便于立即在右侧配置属性。
function addNode(nodeType) {
  const names = { start: '开始', approval: '审批节点', condition: '条件网关', parallel: '并行网关', end: '结束' };
  const index = graphNodes.value.length;
  const id = `${nodeType}_${Date.now().toString(36)}${Math.random().toString(36).slice(2, 5)}`;
  const node = makeNode(id, nodeType, names[nodeType], 180 + (index % 3) * 200, 60 + Math.floor(index / 3) * 130);
  graphNodes.value.push(node);
  selectedNodeId.value = id;
  selectedEdgeId.value = null;
}
// 画布连线事件：拒绝自连与重复连接，生成带默认条件组的连线并选中。
function handleConnect(connection) {
  if (!connection?.source || !connection?.target) return;
  if (connection.source === connection.target) {
    message.warning('不能连接节点自身');
    return;
  }
  if (graphEdges.value.some((edge) => edge.source === connection.source && edge.target === connection.target)) {
    message.warning('两个节点之间已存在连线');
    return;
  }
  const edge = makeEdge(connection.source, connection.target);
  graphEdges.value.push(edge);
  selectedEdgeId.value = edge.id;
  selectedNodeId.value = null;
}
// 节点点击：选中节点并切换到基础属性页签。
function handleNodeClick({ node }) {
  selectedNodeId.value = node.id;
  selectedEdgeId.value = null;
  nodeTabKey.value = 'basic';
}
// 连线点击：选中连线以配置名称与条件。
function handleEdgeClick({ edge }) {
  selectedEdgeId.value = edge.id;
  selectedNodeId.value = null;
}
// 画布空白点击：清除选中状态，右侧回到申请变量配置。
function handlePaneClick() {
  selectedNodeId.value = null;
  selectedEdgeId.value = null;
}
// 当前选中节点对象。
const selectedNode = computed(() => graphNodes.value.find((node) => node.id === selectedNodeId.value) || null);
// 当前选中连线对象。
const selectedEdge = computed(() => graphEdges.value.find((edge) => edge.id === selectedEdgeId.value) || null);
// 删除当前选中节点（同时删除关联连线）或选中连线。
function removeSelection() {
  if (selectedEdgeId.value) {
    graphEdges.value = graphEdges.value.filter((edge) => edge.id !== selectedEdgeId.value);
    selectedEdgeId.value = null;
    return;
  }
  if (selectedNodeId.value) {
    const id = selectedNodeId.value;
    graphNodes.value = graphNodes.value.filter((node) => node.id !== id);
    graphEdges.value = graphEdges.value.filter((edge) => edge.source !== id && edge.target !== id);
    selectedNodeId.value = null;
  }
}

// 变量默认值控制：规范化字符串/数字/布尔/多值默认值，空值视为未设置。
function normalizeEditorDefault(item) {
  const value = item.defaultValue;
  if (item.type === 'string') return typeof value === 'string' && value.trim() !== '' ? value : undefined;
  if (item.type === 'number') return typeof value === 'number' && !Number.isNaN(value) ? value : undefined;
  if (item.type === 'boolean') return typeof value === 'boolean' ? value : undefined;
  if (item.type === 'list') return Array.isArray(value) && value.length ? value : undefined;
  return undefined;
}
// 新增空白申请变量行。
function addVariable() {
  variables.value.push({ key: '', label: '', type: 'string', required: false, options: [], defaultValue: undefined });
}
// 删除指定申请变量行。
function removeVariable(index) {
  variables.value.splice(index, 1);
}
// 变量类型切换：非文本/多值类型清空选项，重新初始化默认值控件。
function onVariableTypeChange(item) {
  if (item.type !== 'string' && item.type !== 'list') item.options = [];
  item.defaultValue = undefined;
}
// 从绑定到当前流程的在线表单导入字段为申请变量：优先使用开始节点选中的表单，类型按表单字段类型映射。
async function importVariablesFromForm() {
  const startNode = graphNodes.value.find((node) => node.data?.nodeType === 'start');
  let formId = startNode?.data?.formId;
  if (!formId && modal.editingId) {
    try {
      const forms = await getForms({ pageIndex: 1, pageSize: 200 });
      const bound = (forms?.items || []).find((item) => item.approvalFlowId === modal.editingId);
      formId = bound?.id;
    } catch {
      formId = undefined;
    }
  }
  if (!formId) {
    message.info('请先在开始节点选择在线表单，或在表单管理中为表单绑定当前流程');
    return;
  }
  try {
    const form = await getForm(formId);
    const fields = safeParseJson(form?.schemaJson, []);
    if (!Array.isArray(fields) || !fields.length) {
      message.info('该表单暂未配置字段');
      return;
    }
    const existingKeys = new Set(variables.value.map((item) => String(item.key || '').toLowerCase()));
    let added = 0;
    for (const field of fields) {
      const key = String(field.key || '').trim();
      if (!key || existingKeys.has(key.toLowerCase())) continue;
      const type = field.type === 'number' ? 'number' : field.type === 'switch' ? 'boolean' : 'string';
      variables.value.push({
        key,
        label: field.label || key,
        type,
        required: !!field.required,
        options: type === 'string' && Array.isArray(field.options) ? [...field.options] : [],
        defaultValue: undefined,
      });
      existingKeys.add(key.toLowerCase());
      added++;
    }
    message.success(added ? `已导入 ${added} 个表单字段` : '表单字段已全部存在');
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 收集并校验申请变量定义：变量标识格式/唯一、名称、选项与默认值合法性校验，返回提交后端所需的结构。
function collectVariableDefs() {
  const defs = [];
  const seen = new Set();
  for (const item of variables.value) {
    const key = String(item.key || '').trim();
    const label = String(item.label || '').trim();
    if (!key) return { error: '申请变量标识不能为空' };
    if (!/^[a-zA-Z][a-zA-Z0-9_]{0,31}$/.test(key)) return { error: `变量标识 ${key} 格式不正确，需以字母开头且仅含字母、数字、下划线，最长 32 位` };
    if (seen.has(key.toLowerCase())) return { error: `变量标识 ${key} 重复` };
    seen.add(key.toLowerCase());
    if (!label) return { error: `变量 ${key} 的中文名称不能为空` };
    if (item.type !== 'string' && item.type !== 'list' && item.options?.length) return { error: `变量「${label}」的类型不支持配置可选值` };
    const options = [...new Set((item.options || []).map((x) => String(x).trim()).filter(Boolean))];
    if (options.length > 50) return { error: `变量「${label}」的可选项不能超过 50 个` };
    let defaultValue = normalizeEditorDefault(item);
    if (item.type === 'string') {
      if (typeof defaultValue === 'string' && options.length && !options.includes(defaultValue)) return { error: `变量「${label}」默认值不在可选项范围内` };
      if (defaultValue === undefined) defaultValue = null;
    } else if (item.type === 'number') {
      if (defaultValue === undefined) defaultValue = null;
    } else if (item.type === 'boolean') {
      if (defaultValue === undefined) defaultValue = null;
    } else if (item.type === 'list') {
      if (Array.isArray(defaultValue)) {
        const items = defaultValue.map((x) => String(x).trim()).filter(Boolean);
        if (options.length) {
          const bad = items.find((x) => !options.includes(x));
          if (bad) return { error: `变量「${label}」默认值包含不在可选项范围内的值：${bad}` };
        }
        defaultValue = items.length ? items : null;
      } else {
        defaultValue = null;
      }
    }
    defs.push({ key, label, type: item.type, required: !!item.required, defaultValue, options });
  }
  return { defs };
}

// 条件字段候选：仅允许从申请变量中选择；operator 按变量类型过滤。
function operatorsForField(fieldKey) {
  const def = currentConditionDefs.value.find((item) => item.key === fieldKey);
  const type = def?.type || 'string';
  const allowed = type === 'number'
    ? ['eq', 'ne', 'gt', 'gte', 'lt', 'lte', 'in']
    : type === 'boolean'
      ? ['eq', 'ne']
      : ['eq', 'ne', 'contains', 'in'];
  return operatorOptions.filter((item) => allowed.includes(item.value));
}
// 收集当前流程变量定义（用于条件字段与运算符校验，即使变量行中存在空键也保留已完整定义的行）。
const currentConditionDefs = computed(() => (variables.value || []).filter((item) => item.key && item.label).map((item) => ({ ...item })));
// 条件字段下拉选项：显示中文名称与标识。
const variableDefsForConditions = computed(() => currentConditionDefs.value);
const conditionFieldOptions = computed(() => variableDefsForConditions.value.map((item) => ({ value: item.key, label: `${item.label}（${item.key}）` })));
// 根据规则字段查找对应变量定义。
function ruleDef(rule) {
  return currentConditionDefs.value.find((item) => item.key === rule.field);
}
// 当前规则可用运算符选项。
function operatorsForRule(rule) {
  return operatorsForField(rule.field);
}
// 推断规则比较值的控件类型：数字变量用数字输入，布尔用是否下拉，in 用多值标签。
function conditionValueType(rule) {
  if (rule.operator === 'in') return 'list';
  return ruleDef(rule)?.type || 'string';
}
// 切换字段：重新设置可用运算符并清空旧值。
function handleConditionFieldChange(rule) {
  const options = operatorsForField(rule.field);
  if (!options.some((item) => item.value === rule.operator)) rule.operator = options[0]?.value || 'eq';
  rule.value = undefined;
}
// 切换运算符：in 需要数组值，其余需要标量值，切换时清空旧值避免类型不匹配。
function handleConditionOperatorChange(rule) {
  rule.value = rule.operator === 'in' ? [] : undefined;
}
// 在选中连线上添加一条条件规则。
function addConditionRule() {
  if (!selectedEdge.value) return;
  if (!selectedEdge.value.data.condition) selectedEdge.value.data.condition = { logic: 'and', conditions: [] };
  const firstDef = variableDefsForConditions.value[0];
  selectedEdge.value.data.condition.conditions.push({ field: firstDef?.key || '', operator: 'eq', value: undefined });
}
// 删除连线上的指定条件规则。
function removeConditionRule(index) {
  selectedEdge.value?.data.condition.conditions.splice(index, 1);
}
// 为当前选中审批节点添加一条字段级权限配置。
function addFieldPermission() {
  if (!selectedNode.value) return;
  if (!Array.isArray(selectedNode.value.data.fieldPermissions)) selectedNode.value.data.fieldPermissions = [];
  selectedNode.value.data.fieldPermissions.push({ field: '', access: 'readonly' });
}
// 开始节点单据类型切换：切换后清空不匹配的具体单据选择（表单或菜单）。
function handleStartBizTypeChange() {
  if (!selectedNode.value) return;
  if (selectedNode.value.data.bizType !== 'form_data') selectedNode.value.data.formId = undefined;
  if (selectedNode.value.data.bizType !== 'sys_menu') selectedNode.value.data.menuId = undefined;
  syncNodeLabel(selectedNode.value);
}

// 从后端图拓扑恢复节点与连线：合并默认属性，兼容缺失字段。
function loadGraphToCanvas(flow) {
  graphNodes.value = [];
  graphEdges.value = [];
  selectedNodeId.value = null;
  selectedEdgeId.value = null;
  const parsed = safeParseJson(flow?.graphJson, null);
  if (parsed && Array.isArray(parsed.nodes) && parsed.nodes.length) {
    for (const raw of parsed.nodes) {
      const props = raw.props || {};
      const data = {
        ...createNodeData(raw.type, raw.name || ''),
        bizType: props.bizType || undefined,
        formId: props.formId || undefined,
        menuId: props.menuId || undefined,
        approveMode: props.approveMode || 'single',
        approveRatio: props.approveRatio ?? 0.6,
        assigneeType: props.assigneeType || 'member',
        assigneeIds: Array.isArray(props.assigneeIds) ? [...props.assigneeIds] : [],
        roleCodes: Array.isArray(props.roleCodes) ? [...props.roleCodes] : [],
        assigneeVariable: props.assigneeVariable || undefined,
        sequential: !!props.sequential,
        noApproverPolicy: props.noApproverPolicy || 'auto_approve',
        noApproverUserId: props.noApproverUserId ?? undefined,
        rejectRule: props.rejectRule || 'terminate',
        notifyChannels: Array.isArray(props.notifyChannels) && props.notifyChannels.length ? [...props.notifyChannels] : ['site'],
        timeoutAction: props.timeoutAction || 'none',
        timeoutHours: props.timeoutHours ?? undefined,
        fieldPermissions: Array.isArray(props.fieldPermissions) ? props.fieldPermissions.map((item) => ({ field: item.field, access: item.access || 'readonly' })) : [],
        ccType: props.ccType || 'member',
        ccIds: Array.isArray(props.ccIds) ? [...props.ccIds] : [],
        ccRoles: Array.isArray(props.ccRoles) ? [...props.ccRoles] : [],
        callback: normalizeCallback(props.callback),
        endStrategy: props.endStrategy || 'auto',
        parallelStrategy: props.parallelStrategy || 'all',
        groupNo: props.groupNo ?? 1,
        remark: props.remark || '',
      };
      const node = { id: raw.id, type: 'default', position: { x: Number(raw.x) || 0, y: Number(raw.y) || 0 }, data, class: `lx-node lx-node-${raw.type}` };
      node.label = formatNodeLabel(node);
      graphNodes.value.push(node);
    }
    for (const raw of parsed.edges || []) {
      const conditions = Array.isArray(raw?.condition?.conditions) ? raw.condition.conditions.map((item) => ({ ...item })) : [];
      const edge = makeEdge(raw.source, raw.target, conditions, raw.name || '');
      edge.id = raw.id;
      graphEdges.value.push(edge);
    }
    return;
  }
  // 历史线性流程：按 nodesJson 顺序转换为 start → 审批节点 → end 的直线流程图，节点条件转为进入连线条件。
  const legacyNodes = parseNodes(flow?.nodesJson);
  let prev = makeNode('start_1', 'start', '开始', 320, 30);
  graphNodes.value.push(prev);
  legacyNodes.forEach((legacy, index) => {
    const mode = legacy.mode === 'all' ? 'all' : legacy.mode === 'ratio' ? 'ratio' : 'any';
    const node = makeNode(`approval_${index + 1}`, 'approval', legacy.name || `审批节点${index + 1}`, 320, 140 + index * 130, {
      approveMode: mode,
      approveRatio: legacy.approveRatio ?? 0.6,
      assigneeType: 'member',
      assigneeIds: Array.isArray(legacy.approvers) ? legacy.approvers.map(Number).filter((x) => x > 0) : [],
      ccType: 'member',
      ccIds: Array.isArray(legacy.cc) ? legacy.cc.map(Number).filter((x) => x > 0) : [],
    });
    graphNodes.value.push(node);
    const condition = legacy.condition && String(legacy.condition.field || '').trim()
      ? [{ field: String(legacy.condition.field).trim(), operator: legacy.condition.operator || 'eq', value: legacy.condition.value }]
      : [];
    graphEdges.value.push(makeEdge(prev.id, node.id, condition));
    prev = node;
  });
  const endNode = makeNode('end_1', 'end', '结束', 320, 140 + legacyNodes.length * 130);
  graphNodes.value.push(endNode);
  graphEdges.value.push(makeEdge(prev.id, endNode.id));
}
// 恢复申请变量编辑行：优先读取 variableDefsJson，历史流程按节点条件推导（与后端派生口径一致）。
function loadVariablesToEditor(flow) {
  variables.value = [];
  const saved = safeParseJson(flow?.variableDefsJson, []);
  if (Array.isArray(saved) && saved.length) {
    variables.value = saved.map((item) => ({
      key: item.key || '',
      label: item.label || '',
      type: ['string', 'number', 'boolean', 'list'].includes(item.type) ? item.type : 'string',
      required: !!item.required,
      options: Array.isArray(item.options) ? [...item.options] : [],
      defaultValue: item.defaultValue === null ? undefined : item.defaultValue,
    }));
    return;
  }
  const seen = new Set();
  for (const node of parseNodes(flow?.nodesJson)) {
    const condition = node?.condition;
    const field = condition && typeof condition.field === 'string' ? condition.field.trim() : '';
    if (!field || seen.has(field.toLowerCase())) continue;
    seen.add(field.toLowerCase());
    const value = condition.value;
    const type = typeof value === 'number' ? 'number' : typeof value === 'boolean' ? 'boolean' : Array.isArray(value) ? 'list' : 'string';
    variables.value.push({ key: field, label: field, type, required: false, options: [], defaultValue: undefined });
  }
}

// 打开新建设计器：重置画布与变量，默认放置开始与结束节点并连线，加载选项。
async function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  modal.loading = true;
  modal.open = true;
  Object.assign(form, { name: '', code: '', description: '', status: 1, categoryId: undefined, formType: 'blank', formId: undefined });
  loadCategories();
  graphNodes.value = [];
  graphEdges.value = [];
  variables.value = [];
  selectedNodeId.value = null;
  selectedEdgeId.value = null;
  await loadDesignerOptions();
  const startNode = makeNode('start_1', 'start', '开始', 320, 40);
  const endNode = makeNode('end_1', 'end', '结束', 320, 280);
  graphNodes.value.push(startNode, endNode);
  graphEdges.value.push(makeEdge('start_1', 'end_1'));
  modal.loading = false;
  nextTick(() => fitView({ padding: 0.25 }));
}
// 打开编辑设计器：加载流程详情并回显基础信息、图拓扑（历史流程自动转换）与变量定义。
async function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  modal.loading = true;
  modal.open = true;
  await loadDesignerOptions();
  try {
    const flow = await getApprovalFlow(record.id);
    Object.assign(form, {
      name: flow.name || '',
      code: flow.code || '',
      description: flow.description || '',
      status: flow.status ?? 1,
      categoryId: flow.categoryId ?? undefined,
      formType: flow.formType || 'blank',
      formId: flow.formId ?? undefined,
    });
    loadVariablesToEditor(flow);
    loadGraphToCanvas(flow);
    nextTick(() => fitView({ padding: 0.25 }));
  } catch {
    modal.open = false;
  } finally {
    modal.loading = false;
  }
}

// 保存前校验图结构、节点属性与连线条件：返回错误文本，校验通过返回空字符串。
function validateGraphForSave(defs) {
  if (!String(form.name || '').trim()) return '请输入流程名称';
  if (!String(form.code || '').trim()) return '请输入流程编码';
  if (!/^[a-zA-Z0-9_-]+$/.test(form.code.trim())) return '流程编码只能包含字母、数字、下划线和短横线';
  const nodes = graphNodes.value;
  const edges = graphEdges.value;
  const starts = nodes.filter((node) => node.data.nodeType === 'start');
  const ends = nodes.filter((node) => node.data.nodeType === 'end');
  if (starts.length !== 1) return '流程图必须且只能有一个开始节点';
  if (ends.length < 1) return '流程图至少需要一个结束节点';
  for (const node of nodes) {
    if (!String(node.data.name || '').trim()) return '节点显示名称不能为空';
    if (node.data.nodeType === 'approval') {
      const data = node.data;
      if (data.assigneeType === 'member' && !(data.assigneeIds || []).length) return `审批节点「${data.name}」至少需要选择一名审批成员`;
      if (data.assigneeType === 'role' && !(data.roleCodes || []).length) return `审批节点「${data.name}」至少需要选择一个审批角色`;
      if (data.assigneeType === 'form_variable' && !String(data.assigneeVariable || '').trim()) return `审批节点「${data.name}」选择表单变量审批人时必须选择审批人变量`;
      if (data.noApproverPolicy === 'assign_user' && !data.noApproverUserId) return `审批节点「${data.name}」无审批人策略为指定人处理时必须选择兜底审批人`;
      if (data.approveMode === 'ratio' && !(Number(data.approveRatio) > 0 && Number(data.approveRatio) <= 1)) return `审批节点「${data.name}」的通过比例必须在 0 到 1 之间`;
      if (data.callback?.enabled && !String(data.callback.url || '').trim()) return `审批节点「${data.name}」启用回调时接口地址不能为空`;
      if (data.timeoutAction && data.timeoutAction !== 'none') {
        const hours = Number(data.timeoutHours);
        if (!(hours > 0 && hours <= 720)) return `审批节点「${data.name}」启用超时处理时，超时小时数必须大于 0 且不超过 720`;
      }
      const permFields = new Set();
      for (const perm of data.fieldPermissions || []) {
        const field = String(perm.field || '').trim();
        if (!field) return `审批节点「${data.name}」的字段权限字段不能为空`;
        if (!defs.some((item) => item.key.toLowerCase() === field.toLowerCase())) return `审批节点「${data.name}」的字段权限字段「${field}」未在申请变量中定义`;
        if (permFields.has(field.toLowerCase())) return `审批节点「${data.name}」的字段权限字段「${field}」重复`;
        permFields.add(field.toLowerCase());
      }
    }
  }
  for (const node of nodes) {
    const outEdges = edges.filter((edge) => edge.source === node.id);
    if (['start', 'approval', 'parallel'].includes(node.data.nodeType) && outEdges.length === 0) {
      return `节点「${node.data.name}」至少需要一条出边`;
    }
    if (node.data.nodeType === 'condition') {
      if (outEdges.length === 0) return `条件网关「${node.data.name}」至少需要一条出边`;
      const defaultCount = outEdges.filter((edge) => !edge.data?.condition?.conditions?.length).length;
      if (defaultCount > 1) return `条件网关「${node.data.name}」最多只能有一条无条件默认出边`;
    }
  }
  for (const edge of edges) {
    const conditions = edge.data?.condition?.conditions || [];
    for (const rule of conditions) {
      if (!String(rule.field || '').trim()) return '连线条件字段不能为空';
      const def = defs.find((item) => item.key.toLowerCase() === String(rule.field).toLowerCase());
      if (!def) return `连线条件字段「${rule.field}」未在申请变量中定义`;
      if (!operatorsForField(rule.field).some((item) => item.value === rule.operator)) return `连线条件字段「${rule.field}」不支持当前运算符`;
      if (rule.operator === 'in') {
        if (!Array.isArray(rule.value) || !rule.value.filter((x) => String(x).trim() !== '').length) return `连线条件「${def.label}」属于比较值不能为空`;
      } else if (rule.value === undefined || rule.value === null || String(rule.value).trim() === '' || Number.isNaN(rule.value)) {
        return `连线条件「${def.label}」比较值不能为空`;
      }
    }
  }
  return '';
}

// 将画布与变量转换为后端保存载荷：graphJson 节点坐标与属性、连线条件、variableDefsJson 与空兼容 nodesJson。
function buildSavePayload(defs) {
  const nodes = graphNodes.value.map((node) => {
    const data = node.data;
    const props = { remark: data.remark || '' };
    if (data.nodeType === 'start') {
      props.bizType = data.bizType || '';
      props.formId = data.bizType === 'form_data' && data.formId ? data.formId : null;
      props.menuId = data.bizType === 'sys_menu' && data.menuId ? data.menuId : null;
    } else if (data.nodeType === 'approval') {
      props.approveMode = data.approveMode;
      props.approveRatio = data.approveMode === 'ratio' ? data.approveRatio : null;
      props.assigneeType = data.assigneeType;
      props.assigneeIds = data.assigneeIds || [];
      props.roleCodes = data.roleCodes || [];
      props.assigneeVariable = data.assigneeType === 'form_variable' ? String(data.assigneeVariable || '').trim() : null;
      props.sequential = !!data.sequential;
      props.noApproverPolicy = data.noApproverPolicy || 'auto_approve';
      props.noApproverUserId = data.noApproverPolicy === 'assign_user' ? data.noApproverUserId || null : null;
      props.rejectRule = 'terminate';
      props.notifyChannels = data.notifyChannels?.length ? data.notifyChannels : ['site'];
      props.timeoutAction = data.timeoutAction || 'none';
      props.timeoutHours = data.timeoutAction && data.timeoutAction !== 'none' ? data.timeoutHours : null;
      props.fieldPermissions = (data.fieldPermissions || [])
        .filter((item) => String(item.field || '').trim())
        .map((item) => ({ field: String(item.field).trim(), access: item.access || 'readonly' }));
      props.ccType = data.ccType || 'member';
      props.ccIds = data.ccIds || [];
      props.ccRoles = data.ccRoles || [];
      props.callback = normalizeCallback(data.callback);
    } else if (data.nodeType === 'parallel') {
      props.groupNo = data.groupNo ?? null;
      props.parallelStrategy = 'all';
    } else if (data.nodeType === 'end') {
      props.endStrategy = 'auto';
    }
    return {
      id: node.id,
      type: data.nodeType,
      name: String(data.name || '').trim(),
      x: Math.round(node.position?.x ?? 0),
      y: Math.round(node.position?.y ?? 0),
      props,
    };
  });
  const edges = graphEdges.value.map((edge) => {
    const conditions = edge.data?.condition?.conditions || [];
    return {
      id: edge.id,
      source: edge.source,
      target: edge.target,
      name: edge.label || '',
      condition: conditions.length
        ? { logic: 'and', conditions: conditions.map((rule) => ({ field: rule.field, operator: rule.operator, value: rule.value })) }
        : null,
    };
  });
  return {
    name: form.name.trim(),
    code: form.code.trim(),
    description: form.description.trim() || undefined,
    nodesJson: '[]',
    graphJson: JSON.stringify({ nodes, edges }),
    variableDefsJson: JSON.stringify(defs),
    status: form.status,
    categoryId: form.categoryId || undefined,
    formType: form.formType || 'blank',
    formId: form.formType === 'custom' ? form.formId || undefined : undefined,
    saveAsDraft: false,
  };
}

// 保存流程：保存草稿仅写入工作副本；保存并发布在保存后调用发布接口生成版本并刷新列表。
async function handleSave(saveAsDraft = false) {
  const variableResult = collectVariableDefs();
  if (variableResult.error) {
    message.warning(variableResult.error);
    return;
  }
  const graphError = validateGraphForSave(variableResult.defs);
  if (graphError) {
    message.warning(graphError);
    return;
  }
  const payload = { ...buildSavePayload(variableResult.defs), saveAsDraft: !!saveAsDraft };
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      const flowId = await createApprovalFlow(payload);
      if (!saveAsDraft) await publishApprovalFlow(flowId, { changeNote: '新建流程' });
      message.success('新增成功');
    } else {
      await updateApprovalFlow(modal.editingId, payload);
      if (!saveAsDraft) await publishApprovalFlow(modal.editingId, { changeNote: '编辑保存并发布' });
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

// 直接发布列表中的流程工作副本并提示结果。
async function handlePublish(record) {
  try {
    await publishApprovalFlow(record.id, { changeNote: '列表快捷发布' });
    message.success('发布成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 打开版本记录弹窗并加载当前流程的发布历史。
async function openVersions(record) {
  versions.open = true;
  versions.flowId = record.id;
  versions.flowName = record.name;
  versions.loading = true;
  try {
    versions.rows = (await getApprovalFlowVersions(record.id)) || [];
  } catch {
    versions.rows = [];
  } finally {
    versions.loading = false;
  }
}

// 查看历史版本快照内容。
function viewVersion(record) {
  versionPreview.data = record;
  versionPreview.open = true;
}

// 回滚到指定历史版本：二次确认后调用回滚接口并刷新版本记录与流程列表。
function handleRollback(record) {
  Modal.confirm({
    title: `确认回滚到版本 v${record.versionNo}？`,
    content: '回滚会复制该版本内容并生成一个新的发布版本，历史版本不会被删除。',
    okText: '回滚',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await rollbackApprovalFlow(versions.flowId, { versionNo: record.versionNo, changeNote: '手动回滚' });
      message.success('回滚成功');
      versionPreview.open = false;
      const list = (await getApprovalFlowVersions(versions.flowId)) || [];
      versions.rows = list;
      loadData();
    },
  });
}

// 打开分类管理弹窗并加载最新分类列表。
async function openCategoryManage() {
  categoryForm.open = false;
  categoryManage.open = true;
  categoryManage.loading = true;
  await loadCategories();
  categoryManage.loading = false;
}

// 编辑或新增分类：传入记录回填表单，传 null 重置为新增状态。
function editCategory(record) {
  if (record) {
    Object.assign(categoryForm, {
      open: true,
      editingId: record.id,
      name: record.name || '',
      code: record.code || '',
      sortNo: record.sortNo ?? 0,
      status: record.status ?? 1,
      roleCodes: Array.isArray(record.roleCodes) ? [...record.roleCodes] : [],
      remark: record.remark || '',
    });
  } else {
    Object.assign(categoryForm, {
      open: true,
      editingId: null,
      name: '',
      code: '',
      sortNo: 0,
      status: 1,
      roleCodes: [],
      remark: '',
    });
  }
}

// 保存分类：校验必填与编码格式后调用新增或编辑接口，成功后刷新分类列表。
async function saveCategory() {
  if (!String(categoryForm.name || '').trim()) {
    message.warning('请输入分类名称');
    return;
  }
  if (!String(categoryForm.code || '').trim()) {
    message.warning('请输入分类编码');
    return;
  }
  if (!/^[a-zA-Z0-9_-]+$/.test(categoryForm.code.trim())) {
    message.warning('分类编码只能包含字母、数字、下划线和短横线');
    return;
  }
  const payload = {
    name: categoryForm.name.trim(),
    code: categoryForm.code.trim(),
    sortNo: Number(categoryForm.sortNo) || 0,
    status: categoryForm.status,
    roleCodes: categoryForm.roleCodes || [],
    remark: categoryForm.remark.trim() || undefined,
  };
  categoryForm.saving = true;
  try {
    if (categoryForm.editingId) {
      await updateApprovalCategory(categoryForm.editingId, payload);
      message.success('修改成功');
    } else {
      await createApprovalCategory(payload);
      message.success('新增成功');
    }
    categoryForm.open = false;
    await loadCategories();
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    categoryForm.saving = false;
  }
}

// 删除分类：二次确认后调用删除接口，分类被流程引用时由后端拒绝并提示。
function handleDeleteCategory(record) {
  Modal.confirm({
    title: `确认删除分类「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteApprovalCategory(record.id);
      message.success('删除成功');
      await loadCategories();
    },
  });
}

onMounted(() => {
  loadData();
  loadCategories();
  loadDesignerOptions();
});
</script>

<style scoped>
.designer-root {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.designer-basic-form {
  margin-bottom: -12px;
}
.designer-body {
  display: grid;
  grid-template-columns: 190px minmax(0, 1fr) 360px;
  gap: 10px;
  height: calc(100vh - 240px);
  min-height: 540px;
  border: 1px solid #e5e7eb;
  border-radius: 8px;
  overflow: hidden;
  background: #f5f7fa;
}
.designer-palette {
  padding: 12px 10px;
  background: #fff;
  border-right: 1px solid #e5e7eb;
  overflow-y: auto;
}
.panel-title {
  font-size: 15px;
  font-weight: 600;
  margin-bottom: 4px;
}
.palette-tip {
  font-size: 12px;
  color: #8c8c8c;
  line-height: 1.5;
  margin-bottom: 10px;
}
.palette-group-title {
  font-size: 12px;
  color: #8c8c8c;
  margin: 10px 0 6px;
}
.palette-node {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  padding: 8px;
  margin-bottom: 8px;
  border: 1px solid #e5e7eb;
  border-radius: 8px;
  background: #fff;
  cursor: pointer;
  text-align: left;
  transition: all 0.15s;
}
.palette-node:hover {
  border-color: #ff5a1f;
  box-shadow: 0 2px 8px rgba(255, 90, 31, 0.12);
}
.palette-node strong {
  display: block;
  font-size: 13px;
  color: #262626;
}
.palette-node small {
  display: block;
  font-size: 11px;
  color: #8c8c8c;
  line-height: 1.4;
}
.palette-icon {
  flex: 0 0 26px;
  height: 26px;
  line-height: 26px;
  text-align: center;
  border-radius: 50%;
  font-size: 12px;
  color: #fff;
  background: #1677ff;
}
.palette-start .palette-icon { background: #13c2c2; }
.palette-end .palette-icon { background: #ff4d4f; }
.palette-condition .palette-icon { background: #fa8c16; }
.palette-parallel .palette-icon { background: #722ed1; }
.designer-canvas-wrap {
  display: flex;
  flex-direction: column;
  min-width: 0;
  background: #fff;
}
.canvas-toolbar {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 10px;
  border-bottom: 1px solid #e5e7eb;
  flex-wrap: wrap;
}
.canvas-hint {
  font-size: 12px;
  color: #8c8c8c;
}
.designer-canvas {
  flex: 1;
  width: 100%;
  min-height: 420px;
  height: 100%;
}
:deep(.vue-flow__node-default) {
  width: auto;
  min-width: 140px;
  padding: 8px 12px;
  border: 2px solid #1677ff;
  border-radius: 8px;
  background: #fff;
  font-size: 12px;
  font-weight: 500;
  white-space: pre-line;
  box-shadow: 0 1px 4px rgba(0, 0, 0, 0.08);
}
:deep(.vue-flow__node-default.lx-node-start) { border-color: #13c2c2; }
:deep(.vue-flow__node-default.lx-node-end) { border-color: #ff4d4f; }
:deep(.vue-flow__node-default.lx-node-condition) { border-color: #fa8c16; border-radius: 14px; }
:deep(.vue-flow__node-default.lx-node-parallel) { border-color: #722ed1; border-radius: 14px; }
:deep(.vue-flow__node-default.selected) { box-shadow: 0 0 0 3px rgba(255, 90, 31, 0.25); }
.designer-props {
  padding: 12px;
  background: #fff;
  border-left: 1px solid #e5e7eb;
  overflow-y: auto;
}
.props-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 8px;
}
.props-title {
  font-size: 15px;
  font-weight: 600;
  color: #262626;
}
.props-subtitle {
  font-size: 12px;
  color: #8c8c8c;
  margin-top: 2px;
}
.props-section-title {
  font-size: 13px;
  font-weight: 600;
  color: #262626;
  margin: 12px 0 8px;
  padding-left: 8px;
  border-left: 3px solid #ff5a1f;
}
.props-form :deep(.ant-form-item) {
  margin-bottom: 10px;
}
.props-hint {
  font-size: 12px;
  color: #8c8c8c;
  line-height: 1.6;
  background: #fafafa;
  border: 1px solid #f0f0f0;
  border-radius: 6px;
  padding: 8px;
  margin-bottom: 8px;
}
.props-inline-hint {
  margin-left: 8px;
  font-size: 12px;
  color: #8c8c8c;
}
.props-empty {
  font-size: 12px;
  color: #8c8c8c;
  text-align: center;
  padding: 18px 8px;
  border: 1px dashed #d9d9d9;
  border-radius: 6px;
  margin-bottom: 10px;
}
.tab-alert {
  margin-bottom: 10px;
}
.variable-list-editor {
  max-height: calc(100vh - 390px);
  overflow-y: auto;
  margin-bottom: 10px;
}
.variable-card {
  border: 1px solid #e5e7eb;
  border-radius: 8px;
  padding: 8px 10px 0;
  margin-bottom: 10px;
  background: #fafafa;
}
.variable-card-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 12px;
  color: #595959;
  margin-bottom: 4px;
}
.compact-item {
  margin-bottom: 8px !important;
}
.condition-row {
  display: grid;
  grid-template-columns: 1fr 1fr 1fr auto;
  gap: 4px;
  align-items: center;
  margin-bottom: 8px;
}
.perm-row {
  grid-template-columns: 1fr 1fr auto;
}
.designer-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.footer-tip {
  font-size: 12px;
  color: #8c8c8c;
}
.toolbar-right {
  margin-left: auto;
}
.muted-text {
  color: #8c8c8c;
  font-size: 12px;
}
.detail-title {
  margin: 16px 0 8px;
  font-weight: 600;
}
.version-json {
  margin: 0;
  padding: 10px;
  border-radius: 6px;
  background: #fafafa;
  font-size: 12px;
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-all;
  max-height: 220px;
  overflow-y: auto;
}
.category-form {
  margin-top: 4px;
}
/* 手机端流程设计器：三栏改为纵向堆叠，节点面板与属性面板内部滚动，画布保持可触控操作高度 */
@media (max-width: 768px) {
  .designer-body {
    grid-template-columns: minmax(0, 1fr);
    height: auto;
    min-height: 0;
    overflow: visible;
  }
  .designer-palette {
    max-height: 200px;
    border-right: none;
    border-bottom: 1px solid #e5e7eb;
  }
  .designer-canvas-wrap {
    height: 420px;
  }
  .designer-canvas {
    height: 420px;
    min-height: 420px;
  }
  .designer-props {
    max-height: 420px;
    border-left: none;
    border-top: 1px solid #e5e7eb;
  }
  .designer-footer {
    flex-direction: column;
    align-items: stretch;
    flex-wrap: wrap;
  }
  .condition-row {
    grid-template-columns: 1fr;
  }
}
</style>

<style>
.lx-flow-designer-modal .ant-modal-body {
  padding-top: 8px;
}
</style>
