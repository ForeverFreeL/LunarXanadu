<!--
  审批实例与待办处理页（approval/instance/index.vue）
  业务定位：分为“我的申请”和“待办审批”两个标签页。我的申请支持按状态筛选、发起新申请、查看详情及撤回进行中的申请；
  待办审批支持按标题/流程关键字查询，对有审批权限的用户提供通过、驳回、转交、加签操作。
  核心交互：发起申请时选择启用流程并填写标题/内容，申请变量通过键值行表单填写（按流程条件字段自动提示并预生成变量行，
  提交时自动组装为后端需要的变量 JSON）；审批操作在弹窗中填写意见后提交并刷新待办与我的申请；
  详情抽屉展示基础信息、按行可读的申请变量（原始内容折叠只读）、审批记录时间线与任务分配明细。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 实例视图切换：mine 我的申请 / todo 待办审批，各自维护独立查询与分页状态 -->
      <a-tabs v-model:activeKey="activeTab">
        <!-- 我的申请：状态筛选、发起入口与申请列表 -->
        <a-tab-pane key="mine" tab="我的申请">
          <!-- 我的申请查询栏：状态筛选、查询/刷新；发起申请按钮位于表格工具栏左侧并按权限显示 -->
          <div class="toolbar">
            <div class="toolbar-left">
              <a-select
                v-model:value="mineQuery.status"
                placeholder="申请状态"
                allow-clear
                style="width: 130px"
                :options="statusOptions"
              />
              <a-button type="primary" @click="handleMineSearch">
                <template #icon><SearchOutlined /></template>
                {{ t('common.search') }}
              </a-button>
              <a-button @click="loadMine">
                <template #icon><ReloadOutlined /></template>
                {{ t('common.refresh') }}
              </a-button>
              <a-button v-if="can('approval:approve')" data-testid="approval-delegation" @click="openDelegations">
                委托代理
              </a-button>
            </div>
          </div>
          <!-- 我的申请表格：展示状态标签，进行中的申请且具备权限时显示撤回按钮 -->
          <app-data-table @refresh="loadMine"
            row-key="id"
            :columns="mineColumns"
            :data-source="mineRows"
            :loading="mineLoading"
            :pagination="minePagination"
            :scroll="{ x: 1000 }"
            @change="handleMineTableChange"
          >
            <template #toolbar-buttons>
              <a-button
                v-if="can('approval:instance:create')"
                type="primary"
                data-testid="approval-start"
                @click="openStart"
              >
                <template #icon><PlusOutlined /></template>
                发起申请
              </a-button>
            </template>
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <a-tag :color="statusMap[record.status]?.color || 'default'">
                  {{ statusMap[record.status]?.label || '未知' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <div class="table-actions">
                  <a-button type="link" size="small" @click="openDetail(record.id)">详情</a-button>
                  <!-- 已关联来源业务单据的申请可打开业务关联详情（审批参与人可见来源单据摘要） -->
                  <a-button
                    v-if="record.bizType && record.bizId"
                    type="link"
                    size="small"
                    data-testid="approval-association-mine"
                    @click="openAssociation(record)"
                  >
                    关联
                  </a-button>
                  <a-button
                    v-if="record.status === 0 && can('approval:instance:create')"
                    type="link"
                    size="small"
                    data-testid="approval-urge"
                    @click="handleUrge(record)"
                  >
                    催办
                  </a-button>
                  <a-button
                    v-if="record.status === 0 && can('approval:instance:create')"
                    type="link"
                    size="small"
                    data-testid="approval-pause"
                    @click="handlePause(record)"
                  >
                    暂停
                  </a-button>
                  <a-button
                    v-if="record.status === 4 && can('approval:instance:create')"
                    type="link"
                    size="small"
                    data-testid="approval-resume"
                    @click="handleResume(record)"
                  >
                    恢复
                  </a-button>
                  <a-button
                    v-if="record.status === 0 && can('approval:instance:create')"
                    type="link"
                    size="small"
                    danger
                    data-testid="approval-withdraw"
                    @click="handleWithdraw(record)"
                  >
                    撤回
                  </a-button>
                  <a-button
                    v-if="(record.status === 0 || record.status === 4) && can('approval:instance:create')"
                    type="link"
                    size="small"
                    danger
                    data-testid="approval-cancel"
                    @click="handleCancel(record)"
                  >
                    取消
                  </a-button>
                  <a-button
                    v-if="can('approval:instance:create')"
                    type="link"
                    size="small"
                    danger
                    data-testid="approval-delete"
                    @click="handleDeleteInstance(record)"
                  >
                    删除
                  </a-button>
                </div>
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>

        <!-- 待办审批：搜索并处理分配给当前用户的审批任务 -->
        <a-tab-pane key="todo" tab="待办审批">
          <!-- 待办工具栏：按申请标题/流程名称搜索与刷新 -->
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input
                v-model:value="taskQuery.keyword"
                placeholder="申请标题 / 流程名称"
                allow-clear
                style="width: 240px"
                @press-enter="handleTaskSearch"
              />
              <a-button type="primary" @click="handleTaskSearch">
                <template #icon><SearchOutlined /></template>
                {{ t('common.search') }}
              </a-button>
              <a-button @click="loadTasks">
                <template #icon><ReloadOutlined /></template>
                {{ t('common.refresh') }}
              </a-button>
            </div>
          </div>
          <!-- 待办任务表格：展示当前节点与签核方式，操作列按审批权限显示通过/驳回/转交/加签 -->
          <app-data-table @refresh="loadTasks"
            row-key="id"
            :columns="taskColumns"
            :data-source="taskRows"
            :loading="taskLoading"
            :pagination="taskPagination"
            :scroll="{ x: 1000 }"
            @change="handleTaskTableChange"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'nodeName'">
                <span>{{ record.nodeName }}</span>
                <a-tag v-if="record.delegateFromName" color="orange" style="margin-left: 4px">代 {{ record.delegateFromName }}</a-tag>
              </template>
              <template v-else-if="column.key === 'mode'">
                <a-tag :color="record.mode === 'all' ? 'purple' : record.mode === 'ratio' ? 'orange' : 'blue'">
                  {{ record.mode === 'all' ? '会签' : record.mode === 'ratio' ? '比例通过' : '或签' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <div class="table-actions">
                  <a-button type="link" size="small" @click="openDetail(record.instanceId)">详情</a-button>
                  <!-- 待办任务所属实例关联了来源业务单据时可查看业务关联详情，便于审批人核对来源单据 -->
                  <a-button
                    v-if="record.bizType && record.bizId"
                    type="link"
                    size="small"
                    data-testid="approval-association-task"
                    @click="openAssociation(record)"
                  >
                    关联
                  </a-button>
                  <template v-if="can('approval:approve')">
                    <a-button type="link" size="small" data-testid="approval-approve" @click="openHandle(record, true)">
                      通过
                    </a-button>
                    <a-button type="link" size="small" danger data-testid="approval-reject" @click="openHandle(record, false)">
                      驳回
                    </a-button>
                    <a-button type="link" size="small" data-testid="approval-transfer" @click="openTaskAction(record, 'transfer')">
                      转交
                    </a-button>
                    <a-button type="link" size="small" data-testid="approval-add-sign" @click="openTaskAction(record, 'add_sign')">
                      加签
                    </a-button>
                  </template>
                </div>
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>
      </a-tabs>
    </a-card>

    <!-- 发起申请弹窗：宽度加宽至 1160px 并使用响应式栅格，选择启用的审批流程，填写标题/内容与结构化申请变量用于条件分支 -->
    <a-modal
      v-model:open="startModal.open"
      title="发起审批申请"
      :confirm-loading="startModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleStart"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="审批流程" required>
              <a-select
                v-model:value="startForm.flowId"
                placeholder="请选择审批流程"
                :options="flowOptions"
                data-testid="approval-flow-select"
                @change="handleFlowChange"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="申请标题" required>
              <a-input v-model:value="startForm.title" :maxlength="200" placeholder="请输入申请标题" data-testid="approval-title" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="申请内容">
              <a-textarea v-model:value="startForm.content" :rows="3" :maxlength="4000" placeholder="请输入申请说明" />
            </a-form-item>
          </a-col>
          <a-col v-if="startVariableDefs.length" :span="24">
            <a-form-item label="申请变量">
              <!-- 流程条件提示：当前流程包含条件网关或节点条件时提示申请人按固定变量填写，系统按变量值流转分支 -->
              <a-alert
                v-if="startFlowHasCondition"
                type="info"
                show-icon
                class="flow-variable-alert"
                data-testid="approval-variable-hint"
                message="当前流程包含条件分支，请按流程要求填写以下申请变量，系统会按变量值决定流转分支"
              />
              <!-- 固定变量区：按流程预先定义的变量清单渲染中文控件（文本/数字/布尔/多值），申请人不能自行新增或修改变量名 -->
              <div class="approval-variables" data-testid="approval-variables">
                <div
                  v-for="def in startVariableDefs"
                  :key="def.key"
                  class="approval-variable-item"
                  :data-testid="`approval-variable-item-${def.key}`"
                >
                  <div class="approval-variable-label">
                    <span>{{ def.label }}<span v-if="def.required" class="required-mark">*</span></span>
                    <span class="approval-variable-key">{{ def.key }}</span>
                  </div>
                  <a-select
                    v-if="def.type === 'string' && def.options.length"
                    v-model:value="startForm.variables[def.key]"
                    :placeholder="`请选择${def.label}`"
                    allow-clear
                    style="width: 100%"
                    :options="variableOptionList(def.options)"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                  <a-input
                    v-else-if="def.type === 'string'"
                    v-model:value="startForm.variables[def.key]"
                    :maxlength="500"
                    :placeholder="`请输入${def.label}`"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                  <a-input-number
                    v-else-if="def.type === 'number'"
                    v-model:value="startForm.variables[def.key]"
                    :placeholder="`请输入${def.label}`"
                    style="width: 100%"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                  <a-select
                    v-else-if="def.type === 'boolean'"
                    v-model:value="startForm.variables[def.key]"
                    :placeholder="`请选择${def.label}`"
                    allow-clear
                    style="width: 100%"
                    :options="booleanVariableOptions"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                  <a-select
                    v-else-if="def.type === 'list' && def.options.length"
                    v-model:value="startForm.variables[def.key]"
                    mode="multiple"
                    :placeholder="`请选择${def.label}`"
                    style="width: 100%"
                    :options="variableOptionList(def.options)"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                  <a-select
                    v-else
                    v-model:value="startForm.variables[def.key]"
                    mode="tags"
                    :placeholder="`请输入${def.label}，可添加多个`"
                    style="width: 100%"
                    :data-testid="`approval-variable-${def.key}`"
                  />
                </div>
              </div>
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 转交/加签弹窗：宽度加宽至 1160px，复用同一表单，按 taskAction.type 切换标题与提示，选择目标用户并填写可选说明 -->
    <a-modal
      v-model:open="taskAction.open"
      :title="taskAction.type === 'transfer' ? '转交审批任务' : '加签审批人'"
      :confirm-loading="taskAction.saving"
      :width="1160"
      destroy-on-close
      @ok="submitTaskAction"
      wrap-class-name="lx-form-modal"
    >
      <p>{{ taskAction.task?.instanceTitle }}（{{ taskAction.task?.nodeName }}）</p>
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item :label="taskAction.type === 'transfer' ? '转交给' : '加签给'" required>
              <a-select
                v-model:value="taskAction.userId"
                show-search
                option-filter-prop="label"
                placeholder="选择目标用户"
                style="width: 100%"
                :options="taskUserOptions"
                data-testid="approval-action-user"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="说明（可选）">
              <a-textarea v-model:value="taskAction.comment" :rows="2" :maxlength="1000" placeholder="请输入说明" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 通过/驳回弹窗：宽度加宽至 1160px，展示申请标题与当前节点，填写可选审批意见后提交 -->
    <a-modal
      v-model:open="handleModal.open"
      :title="handleModal.approved ? '通过审批' : '驳回审批'"
      :confirm-loading="handleModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSubmit"
      wrap-class-name="lx-form-modal"
    >
      <p>{{ handleModal.task?.instanceTitle }}（{{ handleModal.task?.nodeName }}）</p>
      <a-textarea v-model:value="handleModal.comment" :rows="3" :maxlength="1000" placeholder="请输入审批意见（可选）" />
    </a-modal>

    <!-- 审批详情抽屉：异步加载实例详情，包含基础信息、审批记录时间线与审批任务明细 -->
    <a-drawer v-model:open="detail.open" title="审批详情" :width="isMobile ? '92%' : 640" destroy-on-close>
      <a-spin :spinning="detail.loading">
        <template v-if="detail.data">
          <!-- 申请基础信息：标题、流程、状态、申请人、时间、内容与申请变量 -->
          <a-descriptions :column="isMobile ? 1 : 2" size="small" bordered>
            <a-descriptions-item label="申请标题" :span="isMobile ? 1 : 2">{{ detail.data.instance.title }}</a-descriptions-item>
            <a-descriptions-item label="流程">{{ detail.data.instance.flowName }}</a-descriptions-item>
            <a-descriptions-item label="流程版本">
              {{ detail.data.instance.flowVersionNo ? `v${detail.data.instance.flowVersionNo}` : '-' }}
            </a-descriptions-item>
            <a-descriptions-item label="状态">
              <a-tag :color="statusMap[detail.data.instance.status]?.color || 'default'">
                {{ statusMap[detail.data.instance.status]?.label || '未知' }}
              </a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="申请人">{{ detail.data.instance.applicantName }}</a-descriptions-item>
            <a-descriptions-item label="发起时间">{{ formatTime(detail.data.instance.createTime) }}</a-descriptions-item>
            <a-descriptions-item label="实例编号">{{ detail.data.instance.id }}</a-descriptions-item>
            <a-descriptions-item label="申请内容" :span="isMobile ? 1 : 2">{{ detail.data.instance.content || '-' }}</a-descriptions-item>
            <!-- 申请变量：按变量名与可读值逐行展示，原始内容折叠为只读查看，不再直接抛出 JSON 文本 -->
            <a-descriptions-item v-if="detail.data.instance.variablesJson" label="申请变量" :span="isMobile ? 1 : 2">
              <div v-if="detailVariableEntries.length" class="variable-list" data-testid="approval-variable-list">
                <div v-for="item in detailVariableEntries" :key="item.key" class="variable-row">
                  <span class="variable-key">
                    {{ item.key }}
                    <a-tag v-if="readonlyFieldSet.has(String(item.key).toLowerCase())" color="default" style="margin-left: 4px">只读</a-tag>
                  </span>
                  <span class="variable-value">{{ item.value }}</span>
                </div>
              </div>
              <div v-else class="variable-invalid">变量数据格式异常，请展开下方内容查看原始记录</div>
              <div v-if="detailHiddenFieldCount > 0" class="field-hidden-hint" data-testid="approval-hidden-field-hint">
                当前审批节点按字段权限隐藏了 {{ detailHiddenFieldCount }} 个字段
              </div>
              <a-collapse ghost size="small" class="variable-raw-collapse">
                <a-collapse-panel key="raw" header="查看原始记录（只读）">
                  <pre class="variable-raw" data-testid="approval-variables-raw">{{ detailVariablesRaw }}</pre>
                </a-collapse-panel>
              </a-collapse>
            </a-descriptions-item>
          </a-descriptions>

          <!-- 审批记录时间线：按时间展示各节点操作人、动作、节点名与审批意见 -->
          <h4 class="detail-title">审批记录</h4>
          <a-timeline v-if="detail.data.records?.length">
            <a-timeline-item v-for="record in detail.data.records" :key="record.id">
              <div>
                <strong>{{ record.operatorName }}</strong>
                <a-tag style="margin-left: 6px">{{ actionLabel(record.action) }}</a-tag>
              </div>
              <div class="record-node">{{ record.nodeName }} · {{ formatTime(record.actionTime) }}</div>
              <div v-if="record.comment" class="record-comment">{{ record.comment }}</div>
            </a-timeline-item>
          </a-timeline>
          <a-empty v-else description="暂无审批记录" />

          <!-- 审批任务明细表：列出各节点审批人、任务状态与处理时间 -->
          <h4 class="detail-title">审批任务</h4>
          <app-data-table
            row-key="id"
            size="small"
            :columns="detailTaskColumns"
            :data-source="detail.data.tasks || []"
            :pagination="false"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <a-tag :color="taskStatusMap[record.status]?.color || 'default'">
                  {{ taskStatusMap[record.status]?.label || '未知' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'assigneeName'">
                <span>{{ record.assigneeName }}</span>
                <a-tag v-if="record.delegateFromName" color="orange" style="margin-left: 4px">代 {{ record.delegateFromName }}</a-tag>
              </template>
              <template v-else-if="column.key === 'handleTime'">{{ formatTime(record.handleTime) }}</template>
            </template>
          </app-data-table>

          <!-- 审批评论：参与人可发表评论并上传附件，作者或管理员可删除评论 -->
          <h4 class="detail-title">审批评论</h4>
          <div class="comment-list" data-testid="approval-comment-list">
            <div v-if="!detail.data.comments?.length" class="comment-empty">暂无评论</div>
            <div v-for="comment in detail.data.comments || []" :key="comment.id" class="comment-item">
              <div class="comment-head">
                <span>
                  <strong>{{ comment.userName }}</strong>
                  <a-tag v-if="comment.nodeName" size="small" style="margin-left: 6px">{{ comment.nodeName }}</a-tag>
                </span>
                <span class="comment-time">
                  {{ formatTime(comment.createTime) }}
                  <a-button
                    v-if="canDeleteComment(comment)"
                    type="link"
                    size="small"
                    danger
                    @click="handleDeleteComment(comment)"
                  >
                    删除
                  </a-button>
                </span>
              </div>
              <div class="comment-content">{{ comment.content }}</div>
              <div v-if="comment.attachments?.length" class="comment-attachments">
                <a
                  v-for="att in comment.attachments"
                  :key="att.id"
                  href="javascript:void(0)"
                  class="comment-attachment"
                  @click="handleDownloadAttachment(att)"
                >
                  {{ att.name }}
                </a>
              </div>
            </div>
          </div>
          <div class="comment-editor" data-testid="approval-comment-editor">
            <a-textarea
              v-model:value="commentForm.content"
              :rows="2"
              :maxlength="2000"
              placeholder="发表审批评论或补充说明"
              data-testid="approval-comment-input"
            />
            <div class="comment-tools">
              <a-upload
                v-model:file-list="commentForm.files"
                :max-count="10"
                :custom-request="handleCommentUpload"
              >
                <a-button size="small">添加附件</a-button>
              </a-upload>
              <a-button
                type="primary"
                size="small"
                :loading="commentForm.saving"
                data-testid="approval-comment-submit"
                @click="submitComment"
              >
                发表评论
              </a-button>
            </div>
          </div>
        </template>
      </a-spin>
    </a-drawer>

    <!-- 业务关联详情弹窗：按申请或任务记录携带的 bizType/bizId 展示来源业务单据及其关联审批、附件、支付、消息、打印记录 -->
    <biz-association-modal
      v-model:open="assoc.open"
      :biz-type="assoc.bizType"
      :biz-id="assoc.bizId"
    />

    <!-- 委托代理弹窗：维护有效期内由代理人代为处理本人审批任务的规则 -->
    <a-modal
      v-model:open="delegation.open"
      title="审批委托代理"
      :width="isMobile ? '94%' : 860"
      :footer="null"
      destroy-on-close
    >
      <div class="toolbar">
        <a-button type="primary" data-testid="delegation-add" @click="editDelegation(null)">新增委托</a-button>
      </div>
      <app-data-table
        row-key="id"
        :columns="delegationColumns"
        :data-source="delegation.rows"
        :loading="delegation.loading"
        :pagination="false"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'delegateeName'">
            {{ record.delegateeName }}
            <a-tag v-if="record.delegatorId === currentUserId" color="blue" style="margin-left: 4px">我委托</a-tag>
            <a-tag v-else color="green" style="margin-left: 4px">委托给我</a-tag>
          </template>
          <template v-else-if="column.key === 'period'">
            {{ formatTime(record.startTime) }} ~ {{ formatTime(record.endTime) }}
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag v-if="record.isEffective" color="green">生效中</a-tag>
            <a-tag v-else-if="record.status === 1" color="default">未生效</a-tag>
            <a-tag v-else color="red">已停用</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <template v-if="record.delegatorId === currentUserId">
                <a-button type="link" size="small" @click="editDelegation(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="handleDeleteDelegation(record)">删除</a-button>
              </template>
            </div>
          </template>
        </template>
      </app-data-table>
      <template v-if="delegation.formOpen">
        <a-divider orientation="left">{{ delegation.editingId ? '编辑委托' : '新增委托' }}</a-divider>
        <a-form layout="vertical" data-testid="delegation-form">
          <a-row :gutter="12">
            <a-col :xs="24" :sm="12" :md="10">
              <a-form-item label="代理人" required>
                <a-select
                  v-model:value="delegationForm.delegateeId"
                  show-search
                  option-filter-prop="label"
                  placeholder="选择代理人"
                  :options="taskUserOptions"
                  data-testid="delegation-delegatee"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="7">
              <a-form-item label="开始时间" required>
                <a-date-picker
                  v-model:value="delegationForm.startTime"
                  show-time
                  value-format="YYYY-MM-DDTHH:mm:ss"
                  placeholder="开始时间"
                  style="width: 100%"
                  data-testid="delegation-start"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="7">
              <a-form-item label="结束时间" required>
                <a-date-picker
                  v-model:value="delegationForm.endTime"
                  show-time
                  value-format="YYYY-MM-DDTHH:mm:ss"
                  placeholder="结束时间"
                  style="width: 100%"
                  data-testid="delegation-end"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="10">
              <a-form-item label="状态">
                <a-select v-model:value="delegationForm.status" :options="delegationStatusOptions" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="24" :md="14">
              <a-form-item label="委托说明">
                <a-input v-model:value="delegationForm.reason" :maxlength="500" placeholder="可选" />
              </a-form-item>
            </a-col>
          </a-row>
          <a-space>
            <a-button type="primary" :loading="delegation.saving" data-testid="delegation-save" @click="saveDelegation">保存委托</a-button>
            <a-button @click="delegation.formOpen = false">取消</a-button>
          </a-space>
        </a-form>
      </template>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  addApprovalComment,
  addSignApprovalTask,
  cancelApproval,
  createApprovalDelegation,
  deleteApprovalComment,
  deleteApprovalDelegation,
  deleteApprovalInstance,
  getApprovalDetail,
  getEnabledApprovalFlows,
  getMyApprovals,
  getMyApprovalTasks,
  getMyDelegations,
  handleApprovalTask,
  pauseApproval,
  resumeApproval,
  startApproval,
  transferApprovalTask,
  updateApprovalDelegation,
  urgeApproval,
  withdrawApproval,
} from '../../../api/approval';
import { downloadFile, getUsers, uploadFile } from '../../../api/system';
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { formatReadableValue, safeParseObject } from '../../../utils/structuredJson';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
import { useIsMobile } from '../../../composables/useResponsive';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 用户 store：用于校验发起申请、撤回审批与审批操作按钮的权限码。
const userStore = useUserStore();
// 是否手机视口（≤768px）：审批详情抽屉宽度与描述列表列数在手机端自适应。
const isMobile = useIsMobile();
// 权限判断辅助函数：传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);
// 当前登录用户主键：用于识别委托记录中“我委托”与“委托给我”的方向以及评论删除权限。
const currentUserId = computed(() => userStore.userInfo?.id);

// 当前激活的标签页：mine 我的申请（默认）或 todo 待办审批。
const activeTab = ref('mine');
// 申请状态筛选项：0 进行中、1 已通过、2 已驳回、3 已撤回。
// 选项由公共字典 approval_instance_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('approval_instance_status', [
  { value: 0, label: '进行中' },
  { value: 1, label: '已通过' },
  { value: 2, label: '已驳回' },
  { value: 3, label: '已撤回' },
  { value: 4, label: '已暂停' },
  { value: 5, label: '已取消' },
], { valueType: 'number' });
// 申请实例状态枚举到标签文本与颜色的映射，用于表格与详情抽屉的状态标签展示。
const statusMap = {
  0: { label: '进行中', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已撤回', color: 'default' },
  4: { label: '已暂停', color: 'orange' },
  5: { label: '已取消', color: 'default' },
};
// 审批任务状态枚举映射：0 待处理、1 已通过、2 已驳回、3 已关闭。
const taskStatusMap = {
  0: { label: '待处理', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已关闭', color: 'default' },
};
// 审批动作编码到中文名称的映射，用于详情时间线中展示操作类型。
const actionLabels = {
  submit: '提交申请',
  approve: '通过',
  reject: '驳回',
  withdraw: '撤回申请',
  cc: '抄送',
  transfer: '转交',
  add_sign: '加签',
  skip: '条件跳过',
  urge: '催办',
  pause: '暂停审批',
  resume: '恢复审批',
  cancel: '取消申请',
};
// 将审批动作编码转为中文标签，未知编码原样返回避免显示空白。
function actionLabel(action) {
  return actionLabels[action] || action;
}

// 我的申请列表请求中的加载标记。
const mineLoading = ref(false);
// 我的申请当前页数据。
const mineRows = ref([]);
// 我的申请筛选条件：仅支持按申请状态过滤。
const mineQuery = reactive({ status: undefined });
// 我的申请分页配置：当前页、每页条数与总条数，支持切换每页条数。
const minePagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 我的申请表格列：标题、流程、状态、申请人、发起时间与操作列。
const mineColumns = [
  { title: '申请标题', dataIndex: 'title', key: 'title', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: t('common.status'), key: 'status', width: 100 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 120 },
  { title: '发起时间', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 420, fixed: 'right' },
];

// 待办任务列表请求中的加载标记。
const taskLoading = ref(false);
// 当前用户待处理的审批任务列表。
const taskRows = ref([]);
// 待办任务筛选条件：keyword 模糊匹配申请标题或流程名称。
const taskQuery = reactive({ keyword: '' });
// 待办任务分页配置：当前页、每页条数与总条数，支持切换每页条数。
const taskPagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 待办任务表格列：申请标题、流程、当前节点、签核方式、申请人、到达时间与操作列。
const taskColumns = [
  { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: '当前节点', dataIndex: 'nodeName', key: 'nodeName', width: 140 },
  { title: '签核方式', key: 'mode', width: 90 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 110 },
  { title: '到达时间', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 320, fixed: 'right' },
];
// 详情抽屉内的审批任务明细表列：节点、审批人、任务状态与处理时间。
const detailTaskColumns = [
  { title: '节点', dataIndex: 'nodeName', key: 'nodeName', width: 120 },
  { title: '审批人', key: 'assigneeName', width: 150 },
  { title: t('common.status'), key: 'status', width: 90 },
  { title: '处理时间', key: 'handleTime', width: 150 },
];
// 委托代理列表列定义：代理人、委托时间段、状态、说明与操作。
const delegationColumns = [
  { title: '代理人', key: 'delegateeName', width: 150 },
  { title: '委托时间段', key: 'period', width: 230 },
  { title: t('common.status'), key: 'status', width: 80 },
  { title: '委托说明', dataIndex: 'reason', key: 'reason', ellipsis: true },
  { title: t('common.actions'), key: 'actions', width: 110, fixed: 'right' },
];
// 委托状态选项：启用/停用。
const delegationStatusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
];

// 加载“我的申请”列表：按状态筛选与分页参数查询，并同步当前页数据和总条数。
async function loadMine() {
  mineLoading.value = true;
  try {
    const data = await getMyApprovals({
      pageIndex: minePagination.current,
      pageSize: minePagination.pageSize,
      status: mineQuery.status ?? undefined,
    });
    mineRows.value = data.items || [];
    minePagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    mineLoading.value = false;
  }
}
// 点击我的申请查询按钮：重置到第一页后按状态筛选条件加载。
function handleMineSearch() {
  minePagination.current = 1;
  loadMine();
}
// 我的申请分页变化：同步页码/每页条数后重新查询。
function handleMineTableChange(pager) {
  minePagination.current = pager.current;
  minePagination.pageSize = pager.pageSize;
  loadMine();
}

// 加载待办审批任务：无 approval:approve 权限时直接清空列表且不发请求；有权限时按关键字分页查询。
async function loadTasks() {
  if (!can('approval:approve')) {
    taskRows.value = [];
    return;
  }
  taskLoading.value = true;
  try {
    const data = await getMyApprovalTasks({
      pageIndex: taskPagination.current,
      pageSize: taskPagination.pageSize,
      keyword: taskQuery.keyword || undefined,
    });
    taskRows.value = data.items || [];
    taskPagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    taskLoading.value = false;
  }
}
// 待办任务查询（按钮或回车）：重置到第一页后按关键字加载。
function handleTaskSearch() {
  taskPagination.current = 1;
  loadTasks();
}
// 待办任务分页变化：同步页码/每页条数后重新查询。
function handleTaskTableChange(pager) {
  taskPagination.current = pager.current;
  taskPagination.pageSize = pager.pageSize;
  loadTasks();
}

// 发起申请弹窗状态：open 控制显隐，saving 控制确定按钮加载并防重复提交。
const startModal = reactive({ open: false, saving: false });
// 可发起的已启用审批流程下拉选项（value 为流程 ID，label 为流程名称）。
const flowOptions = ref([]);
// 已启用审批流程完整列表：保留流程变量定义 variableDefsJson 用于渲染固定中文申请控件。
const flowDefs = ref([]);
// 发起申请表单：flowId 选中流程，title/content 为申请信息，variables 键为变量标识、值为按类型填写的值。
const startForm = reactive({ flowId: undefined, title: '', content: '', variables: {} });
// 布尔类型变量下拉选项：是/否映射后端 true/false。
const booleanVariableOptions = [
  { value: true, label: '是' },
  { value: false, label: '否' },
];

// 安全解析 JSON 文本：空值或格式错误时返回兜底值，避免流程配置异常阻断弹窗渲染。
function safeParseJson(text, fallback) {
  if (typeof text !== 'string' || !text.trim() || text.trim() === '{}' || text.trim() === '[]') return fallback;
  try {
    return JSON.parse(text);
  } catch {
    return fallback;
  }
}

// 解析流程兼容节点 JSON：兼容空值、非法 JSON 与非数组内容，统一安全回退为空数组。
function parseFlowNodes(nodesJson) {
  const parsed = safeParseJson(nodesJson, []);
  return Array.isArray(parsed) ? parsed : [];
}

// 解析流程图形拓扑 JSON：返回 { nodes, edges }，格式异常时保持空数组以安全回退。
function parseFlowGraph(graphJson) {
  const parsed = safeParseJson(graphJson, {});
  return {
    nodes: Array.isArray(parsed?.nodes) ? parsed.nodes : [],
    edges: Array.isArray(parsed?.edges) ? parsed.edges : [],
  };
}

// 规范化单个变量定义：类型仅支持 string/number/boolean/list，选项始终为去重非空字符串数组，
// 默认值按类型保留原始值，供渲染默认值回填与前端校验使用。
function normalizeVariableDef(raw) {
  if (!raw || typeof raw !== 'object' || !raw.key || !/^[a-zA-Z][a-zA-Z0-9_]{0,31}$/.test(String(raw.key).trim())) return null;
  const type = ['string', 'number', 'boolean', 'list'].includes(raw.type) ? raw.type : 'string';
  const options = Array.isArray(raw.options)
    ? [...new Set(raw.options.map((x) => String(x ?? '').trim()).filter(Boolean))]
    : [];
  return {
    key: String(raw.key).trim(),
    label: String(raw.label || raw.key).trim(),
    type,
    required: !!raw.required,
    options,
    defaultValue: raw.defaultValue,
  };
}

// 历史条件流程变量推导：流程未保存 variableDefsJson 时，按节点 condition 字段去重推导非必填变量定义，
// 与后端派生口径保持一致（数字/布尔/多值/文本）。
function deriveLegacyVariableDefs(nodes) {
  const result = [];
  const seen = new Set();
  for (const node of nodes) {
    const condition = node && typeof node === 'object' ? node.condition : null;
    const field = condition && typeof condition.field === 'string' ? condition.field.trim() : '';
    if (!field) continue;
    const dedupeKey = field.toLowerCase();
    if (seen.has(dedupeKey)) continue;
    seen.add(dedupeKey);
    const value = condition.value;
    let type = 'string';
    if (typeof value === 'number') type = 'number';
    else if (typeof value === 'boolean') type = 'boolean';
    else if (Array.isArray(value)) type = 'list';
    result.push({ key: field, label: field, type, required: false, options: [], defaultValue: null });
  }
  return result;
}

// 解析流程变量定义清单：优先读取 variableDefsJson；历史无定义流程回退按节点条件字段推导固定变量。
function parseFlowVariableDefs(flow) {
  const raw = safeParseJson(flow?.variableDefsJson, []);
  if (Array.isArray(raw) && raw.length) {
    return raw.map(normalizeVariableDef).filter(Boolean);
  }
  return deriveLegacyVariableDefs(parseFlowNodes(flow?.nodesJson));
}

// 当前所选流程的固定申请变量定义列表。
const startVariableDefs = computed(() => {
  const flow = flowDefs.value.find((item) => item.id === startForm.flowId);
  if (!flow) return [];
  return parseFlowVariableDefs(flow);
});

// 当前所选流程是否包含条件分支：图形流程检查连线条件，历史流程检查节点条件，用于展示条件提示。
const startFlowHasCondition = computed(() => {
  const flow = flowDefs.value.find((item) => item.id === startForm.flowId);
  if (!flow) return false;
  const graph = parseFlowGraph(flow.graphJson);
  if (graph.edges.some((edge) => Array.isArray(edge?.condition?.conditions) && edge.condition.conditions.length > 0)) return true;
  if (graph.nodes.some((node) => node?.type === 'condition')) return true;
  return parseFlowNodes(flow.nodesJson).some((node) => node?.condition && String(node.condition.field || '').trim());
});

// 将字符串选项列表转换为 a-select 所需的 { label, value } 选项结构。
function variableOptionList(options) {
  return (options || []).map((item) => ({ value: item, label: item }));
}

// 判断变量值是否为空：空字符串、空白文本、null/undefined 与空数组均视为未填写；数字 0 与布尔 false 为有效值。
function isEmptyVariableValue(value) {
  if (value === null || value === undefined) return true;
  if (typeof value === 'string') return value.trim() === '';
  if (Array.isArray(value)) return value.length === 0;
  return false;
}

// 按变量类型计算默认值：仅当默认值非空且类型匹配时返回，数值与布尔保持原始类型，列表返回浅拷贝。
function defaultVariableValue(def) {
  const dv = def.defaultValue;
  if (def.type === 'boolean') return typeof dv === 'boolean' ? dv : undefined;
  if (def.type === 'number') {
    if (typeof dv === 'number') return dv;
    if (typeof dv === 'string' && dv.trim() !== '' && !Number.isNaN(Number(dv))) return Number(dv);
    return undefined;
  }
  if (def.type === 'list') return Array.isArray(dv) && dv.length ? dv.map(String) : undefined;
  return typeof dv === 'string' && dv.trim() !== '' ? dv : undefined;
}

// 切换流程时同步变量值：保留同名字段已填写内容，未填写字段按定义回填默认值，丢弃不属于当前流程的变量键。
function syncFlowVariables(preserve) {
  const prev = preserve && startForm.variables ? startForm.variables : {};
  const next = {};
  for (const def of startVariableDefs.value) {
    if (Object.prototype.hasOwnProperty.call(prev, def.key) && !isEmptyVariableValue(prev[def.key])) {
      next[def.key] = prev[def.key];
      continue;
    }
    const defaultValue = defaultVariableValue(def);
    if (defaultValue !== undefined) next[def.key] = defaultValue;
  }
  startForm.variables = next;
}

// 切换审批流程：按新流程的固定变量定义同步变量值与默认值。
function handleFlowChange() {
  syncFlowVariables(true);
}

// 打开发起申请弹窗：拉取启用流程列表，默认选中第一个流程并按流程变量定义初始化固定控件与默认值。
async function openStart() {
  try {
    const flows = (await getEnabledApprovalFlows()) || [];
    flowDefs.value = flows;
    flowOptions.value = flows.map((item) => ({ value: item.id, label: item.name }));
  } catch {
    flowDefs.value = [];
    flowOptions.value = [];
  }
  Object.assign(startForm, { flowId: flowOptions.value[0]?.value, title: '', content: '', variables: {} });
  syncFlowVariables(false);
  startModal.open = true;
}

// 收集并校验固定变量：按变量定义执行必填、数字、布尔、文本选项与多值选项校验，只收集已填写的变量；
// 校验失败返回 { error }，校验通过返回 { variables } 供序列化为 variablesJson 提交。
function collectStartVariables() {
  const variables = {};
  for (const def of startVariableDefs.value) {
    let value = startForm.variables?.[def.key];
    if (isEmptyVariableValue(value)) {
      if (def.required) return { error: `请填写「${def.label}」` };
      continue;
    }
    if (def.type === 'number') {
      const num = typeof value === 'number' ? value : Number(value);
      if (typeof value === 'boolean' || Number.isNaN(num)) return { error: `「${def.label}」必须是数字` };
      value = num;
    } else if (def.type === 'boolean') {
      if (typeof value !== 'boolean') return { error: `「${def.label}」必须是布尔值` };
    } else if (def.type === 'string') {
      value = String(value);
      if (def.options.length && !def.options.includes(value)) return { error: `「${def.label}」取值不在可选范围内` };
    } else if (def.type === 'list') {
      const items = (Array.isArray(value) ? value : [value])
        .filter((item) => !isEmptyVariableValue(item))
        .map((item) => String(item).trim());
      if (!items.length) {
        if (def.required) return { error: `请填写「${def.label}」` };
        continue;
      }
      if (def.options.length) {
        const invalid = items.find((item) => !def.options.includes(item));
        if (invalid) return { error: `「${def.label}」包含不可选值：${invalid}` };
      }
      value = items;
    }
    variables[def.key] = value;
  }
  return { variables };
}

// 提交发起申请：校验流程、标题与固定变量，已填写变量序列化为 JSON 后提交，成功后刷新我的申请与待办列表。
async function handleStart() {
  if (!startForm.flowId) {
    message.warning('请选择审批流程');
    return;
  }
  if (!startForm.title.trim()) {
    message.warning('请输入申请标题');
    return;
  }
  const collected = collectStartVariables();
  if (collected.error) {
    message.warning(collected.error);
    return;
  }
  const variables = collected.variables || {};
  const variablesJson = Object.keys(variables).length ? JSON.stringify(variables) : undefined;
  startModal.saving = true;
  try {
    await startApproval({
      flowId: startForm.flowId,
      title: startForm.title.trim(),
      content: startForm.content.trim() || undefined,
      variablesJson,
    });
    message.success('发起成功');
    startModal.open = false;
    activeTab.value = 'mine';
    loadMine();
    loadTasks();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    startModal.saving = false;
  }
}

// 详情抽屉申请变量解析结果：合法对象转换回对象用于逐行展示，非法或空值返回 null。
const detailVariablesParsed = computed(() => {
  const raw = detail.data?.instance?.variablesJson;
  if (!raw) return null;
  return safeParseObject(raw);
});
// 详情抽屉申请变量可读行列表：键名与值逐行展示，数组用顿号连接、对象紧凑展示。
const detailVariableEntries = computed(() => {
  const parsed = detailVariablesParsed.value;
  if (!parsed) return [];
  return Object.entries(parsed).map(([key, value]) => ({
    key,
    value: formatReadableValue(value) || '（空）',
  }));
});
// 详情抽屉原始变量内容：优先格式化合法对象，解析失败时保留原始文本，仅作只读查看。
const detailVariablesRaw = computed(() => {
  const raw = detail.data?.instance?.variablesJson || '';
  if (detailVariablesParsed.value) return JSON.stringify(detailVariablesParsed.value, null, 2);
  return raw;
});
// 当前查看人节点只读字段集合（小写键）：用于变量行展示“只读”标记。
const readonlyFieldSet = computed(() => new Set(
  (detail.data?.fieldPermissions || [])
    .filter((item) => item.access === 'readonly')
    .map((item) => String(item.field || '').toLowerCase()),
));
// 当前查看人节点隐藏字段数量：用于提示部分申请变量已按权限隐藏。
const detailHiddenFieldCount = computed(() => (detail.data?.fieldPermissions || []).filter((item) => item.access === 'hidden').length);

// 通过/驳回弹窗状态：approved 区分通过与驳回，task 保存当前操作任务，comment 为审批意见。
const handleModal = reactive({ open: false, saving: false, approved: true, task: null, comment: '' });
// 打开审批处理弹窗：记录目标任务与通过/驳回方向，清空上次意见后展示。
function openHandle(task, approved) {
  handleModal.task = task;
  handleModal.approved = approved;
  handleModal.comment = '';
  handleModal.open = true;
}
// 提交通过或驳回：携带裁剪后的可选意见调用审批任务接口，成功后关闭弹窗并同时刷新待办与我的申请列表。
async function handleSubmit() {
  handleModal.saving = true;
  try {
    await handleApprovalTask(handleModal.task.id, {
      approved: handleModal.approved,
      comment: handleModal.comment.trim() || undefined,
    });
    message.success(handleModal.approved ? '已通过' : '已驳回');
    handleModal.open = false;
    loadTasks();
    loadMine();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    handleModal.saving = false;
  }
}

// 转交/加签弹窗状态：type 区分 transfer 转交与 add_sign 加签，userId 为目标用户，comment 为说明。
const taskAction = reactive({ open: false, saving: false, type: 'transfer', task: null, userId: undefined, comment: '' });
// 转交/加签目标用户下拉选项（用户 ID -> 姓名（账号）），首次打开弹窗时加载并缓存。
const taskUserOptions = ref([]);
// 加载转交/加签可选用户：已有缓存时直接返回避免重复请求；最多加载 200 个用户。
async function loadTaskUsers() {
  if (taskUserOptions.value.length) return;
  try {
    const data = await getUsers({ pageIndex: 1, pageSize: 200 });
    taskUserOptions.value = (data.items || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.account}）`,
    }));
  } catch {
    taskUserOptions.value = [];
  }
}
// 打开转交/加签弹窗：确保目标用户选项已加载，记录任务与动作类型，重置目标用户和说明。
async function openTaskAction(task, type) {
  await loadTaskUsers();
  taskAction.task = task;
  taskAction.type = type;
  taskAction.userId = undefined;
  taskAction.comment = '';
  taskAction.open = true;
}
// 提交转交或加签：校验目标用户必选，按 type 分别调用转交接口或加签接口，成功后关闭弹窗并刷新待办列表。
async function submitTaskAction() {
  if (!taskAction.userId) {
    message.warning('请选择目标用户');
    return;
  }
  taskAction.saving = true;
  const payload = { userId: taskAction.userId, comment: taskAction.comment.trim() || undefined };
  try {
    if (taskAction.type === 'transfer') {
      await transferApprovalTask(taskAction.task.id, payload);
      message.success('转交成功');
    } else {
      await addSignApprovalTask(taskAction.task.id, payload);
      message.success('加签成功');
    }
    taskAction.open = false;
    loadTasks();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    taskAction.saving = false;
  }
}

// 审批详情抽屉状态：open 控制抽屉，loading 控制 Spin，data 为详情接口返回的实例/记录/任务聚合数据。
const detail = reactive({ open: false, loading: false, data: null });
// 打开审批详情：立即打开抽屉并清空旧数据，异步拉取详情后渲染时间线与任务表，失败时 loading 结束展示空态。
async function openDetail(id) {
  detail.open = true;
  detail.data = null;
  detail.loading = true;
  commentForm.content = '';
  commentForm.files = [];
  try {
    detail.data = await getApprovalDetail(id);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    detail.loading = false;
  }
}

// 撤回进行中的申请：危险操作二次确认后调用撤回接口，成功后刷新我的申请与待办列表。
function handleWithdraw(record) {
  Modal.confirm({
    title: `确认撤回申请「${record.title}」？`,
    okText: '撤回',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await withdrawApproval(record.id);
        message.success('已撤回');
        loadMine();
        loadTasks();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

// 实例运行控制操作：暂停、恢复、取消、删除、催办成功后统一刷新我的申请与待办列表。
function handlePause(record) {
  Modal.confirm({
    title: `确认暂停申请「${record.title}」？`,
    content: '暂停期间审批人无法处理该申请，可随时恢复。',
    okText: '暂停',
    cancelText: '取消',
    async onOk() {
      await pauseApproval(record.id);
      message.success('已暂停');
      loadMine();
      loadTasks();
    },
  });
}
// 恢复已暂停的申请。
async function handleResume(record) {
  try {
    await resumeApproval(record.id);
    message.success('已恢复');
    loadMine();
    loadTasks();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 取消审批中或已暂停的申请。
function handleCancel(record) {
  Modal.confirm({
    title: `确认取消申请「${record.title}」？`,
    content: '取消后流程终止，待办任务将自动关闭且不可恢复。',
    okText: '取消申请',
    okType: 'danger',
    cancelText: '返回',
    async onOk() {
      await cancelApproval(record.id);
      message.success('已取消');
      loadMine();
      loadTasks();
    },
  });
}
// 删除申请实例：运行中实例会先自动取消并保留留痕，随后从列表隐藏。
function handleDeleteInstance(record) {
  Modal.confirm({
    title: `确认删除申请「${record.title}」？`,
    content: '删除后该申请不再显示在列表中，运行中的申请会先自动取消。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteApprovalInstance(record.id);
      message.success('删除成功');
      loadMine();
      loadTasks();
    },
  });
}
// 催办当前申请的待办审批人：同一实例 5 分钟内仅可催办一次，由后端校验。
async function handleUrge(record) {
  try {
    await urgeApproval(record.id);
    message.success('已发送催办');
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 评论编辑状态：content 为评论正文，files 为已上传附件列表，saving 防重复提交。
const commentForm = reactive({ content: '', files: [], saving: false });
// 判断当前用户是否可删除评论：评论作者本人或超级管理员。
function canDeleteComment(comment) {
  return userStore.isSuperAdmin || String(userStore.userInfo?.id) === String(comment.userId);
}
// 评论附件自定义上传：上传成功后回写文件记录主键到上传列表项，供评论提交时携带。
async function handleCommentUpload(options) {
  try {
    const result = await uploadFile(options.file);
    const fileId = result?.id;
    if (!fileId) throw new Error('文件上传未返回主键');
    const item = commentForm.files.find((file) => file.uid === options.file.uid) || options.file;
    item.fileId = fileId;
    item.name = result.originalName || item.name;
    item.status = 'done';
    options.onSuccess?.(result, item);
  } catch (error) {
    options.onError?.(error);
  }
}
// 提交评论：校验内容非空与附件上传完成，成功后清空编辑区并刷新详情评论列表。
async function submitComment() {
  const content = String(commentForm.content || '').trim();
  if (!content) {
    message.warning('请输入评论内容');
    return;
  }
  const pendingUpload = commentForm.files.some((file) => file.status === 'uploading');
  if (pendingUpload) {
    message.warning('附件正在上传，请稍候');
    return;
  }
  const attachmentIds = commentForm.files.map((file) => file.fileId).filter(Boolean);
  commentForm.saving = true;
  try {
    await addApprovalComment(detail.data.instance.id, { content, attachmentIds });
    message.success('评论成功');
    commentForm.content = '';
    commentForm.files = [];
    const id = detail.data.instance.id;
    detail.data = await getApprovalDetail(id);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    commentForm.saving = false;
  }
}
// 删除评论：二次确认后调用删除接口并刷新详情。
function handleDeleteComment(comment) {
  Modal.confirm({
    title: '确认删除这条评论？',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteApprovalComment(comment.id);
      message.success('删除成功');
      const id = detail.data.instance.id;
      detail.data = await getApprovalDetail(id);
    },
  });
}
// 下载评论附件：调用文件下载接口生成 Blob 并以原文件名触发浏览器下载。
async function handleDownloadAttachment(att) {
  try {
    const blob = await downloadFile(att.id);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = att.name || `attachment-${att.id}`;
    link.click();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 委托代理弹窗状态：列表加载、打开、表单显隐与编辑主键。
const delegation = reactive({ open: false, loading: false, rows: [], formOpen: false, editingId: null, saving: false });
// 委托编辑表单：代理人、起止时间字符串、委托说明与启用状态。
const delegationForm = reactive({ delegateeId: undefined, startTime: '', endTime: '', reason: '', status: 1 });
// 将 Date 格式化为后端可解析的本地时间字符串 YYYY-MM-DDTHH:mm:ss。
function formatLocalDateTime(date) {
  const pad = (value) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`;
}
// 加载当前用户相关的审批委托列表。
async function loadDelegations() {
  delegation.loading = true;
  try {
    delegation.rows = (await getMyDelegations()) || [];
  } catch {
    delegation.rows = [];
  } finally {
    delegation.loading = false;
  }
}
// 打开委托代理弹窗：加载可选用户（代理人）与本人相关委托记录。
async function openDelegations() {
  delegation.open = true;
  delegation.formOpen = false;
  await loadTaskUsers();
  await loadDelegations();
}
// 打开委托新增或编辑表单：传入记录回填表单，传 null 重置并默认时间为当前到次日。
function editDelegation(record) {
  if (record) {
    Object.assign(delegationForm, {
      delegateeId: record.delegateeId,
      startTime: String(record.startTime || '').replace(' ', 'T').slice(0, 19),
      endTime: String(record.endTime || '').replace(' ', 'T').slice(0, 19),
      reason: record.reason || '',
      status: record.status ?? 1,
    });
    delegation.editingId = record.id;
  } else {
    const start = new Date();
    const end = new Date(start.getTime() + 24 * 60 * 60 * 1000);
    Object.assign(delegationForm, {
      delegateeId: undefined,
      startTime: formatLocalDateTime(start),
      endTime: formatLocalDateTime(end),
      reason: '',
      status: 1,
    });
    delegation.editingId = null;
  }
  delegation.formOpen = true;
}
// 保存委托：校验代理人、起止时间后调用新增或编辑接口，并刷新委托列表。
async function saveDelegation() {
  if (!delegationForm.delegateeId) {
    message.warning('请选择代理人');
    return;
  }
  if (!delegationForm.startTime || !delegationForm.endTime) {
    message.warning('请选择委托开始与结束时间');
    return;
  }
  if (new Date(delegationForm.startTime) >= new Date(delegationForm.endTime)) {
    message.warning('委托结束时间必须晚于开始时间');
    return;
  }
  const payload = {
    delegateeId: delegationForm.delegateeId,
    startTime: delegationForm.startTime,
    endTime: delegationForm.endTime,
    reason: delegationForm.reason.trim() || undefined,
    status: delegationForm.status,
  };
  delegation.saving = true;
  try {
    if (delegation.editingId) {
      await updateApprovalDelegation(delegation.editingId, payload);
      message.success('修改成功');
    } else {
      await createApprovalDelegation(payload);
      message.success('新增成功');
    }
    delegation.formOpen = false;
    await loadDelegations();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    delegation.saving = false;
  }
}
// 删除本人设置的委托：二次确认后调用删除接口并刷新列表。
function handleDeleteDelegation(record) {
  Modal.confirm({
    title: `确认删除委托给「${record.delegateeName}」的委托？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteApprovalDelegation(record.id);
      message.success('删除成功');
      await loadDelegations();
    },
  });
}

// 业务关联详情弹窗状态：open 控制显隐，bizType/bizId 来自当前申请或任务所属实例关联的业务对象
const assoc = reactive({ open: false, bizType: '', bizId: null });
// 打开审批记录关联的来源业务对象详情：要求记录已携带 bizType/bizId，未关联时忽略
function openAssociation(record) {
  if (!record?.bizType || !record?.bizId) return;
  assoc.bizType = record.bizType;
  assoc.bizId = record.bizId;
  assoc.open = true;
}

onMounted(() => {
  // 首屏加载我的申请列表；loadTasks 内部会先判断是否具备审批权限。
  loadMine();
  loadTasks();
});
</script>

<style scoped>
.detail-title {
  margin: 20px 0 12px;
  font-weight: 600;
}
.record-node {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-top: 2px;
}
.record-comment {
  margin-top: 4px;
  white-space: pre-wrap;
}
/* 发起申请弹窗的流程条件提示区：浅色背景与标签列表，帮助用户理解需要填写哪些变量 */
.flow-variable-alert {
  margin-bottom: 10px;
}
.flow-variable-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.flow-variable-empty {
  margin-bottom: 8px;
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
/* 固定申请变量区：按流程变量定义逐项渲染中文控件，两列网格布局适配宽弹窗 */
.approval-variables {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px 16px;
}
.approval-variable-item {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.approval-variable-label {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  color: var(--lx-text-primary, #262626);
}
.approval-variable-key {
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
.required-mark {
  margin-left: 2px;
  color: #ff4d4f;
}
/* 详情抽屉申请变量逐行展示：左列变量名、右列可读值，边框分隔便于阅读 */
.variable-list {
  width: 100%;
  border: 1px solid var(--lx-border-color, #f0f0f0);
  border-radius: 6px;
  overflow: hidden;
}
.variable-row {
  display: flex;
  gap: 12px;
  padding: 8px 10px;
  border-bottom: 1px solid var(--lx-border-color, #f0f0f0);
  font-size: 13px;
  line-height: 1.5;
}
.variable-row:last-child {
  border-bottom: none;
}
.variable-key {
  flex: 0 0 140px;
  color: var(--lx-text-secondary, #595959);
  word-break: break-all;
}
.variable-value {
  flex: 1;
  color: var(--lx-text-primary, #262626);
  word-break: break-all;
  white-space: pre-wrap;
}
.variable-invalid {
  margin-bottom: 6px;
  font-size: 12px;
  color: var(--lx-warning-color, #faad14);
}
/* 原始记录折叠区：仅作为只读排查入口，字号与代码块保持一致 */
.variable-raw-collapse {
  margin-top: 4px;
}
.variable-raw {
  margin: 0;
  padding: 10px;
  border-radius: 6px;
  background: var(--lx-canvas-bg, #fafafa);
  white-space: pre-wrap;
  word-break: break-all;
  font-size: 12px;
  line-height: 1.6;
}
/* 审批评论区：列表分隔、评论头与正文排版，附件展示为可点击下载链接 */
.comment-list {
  border: 1px solid var(--lx-border-color, #f0f0f0);
  border-radius: 6px;
  padding: 4px 12px;
  margin-bottom: 12px;
}
.comment-empty {
  color: #8c8c8c;
  font-size: 12px;
  padding: 8px 0;
}
.comment-item {
  padding: 10px 0;
  border-bottom: 1px solid var(--lx-border-color, #f0f0f0);
}
.comment-item:last-child {
  border-bottom: none;
}
.comment-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  font-size: 13px;
}
.comment-time {
  color: #8c8c8c;
  font-size: 12px;
}
.comment-content {
  margin-top: 6px;
  white-space: pre-wrap;
  word-break: break-word;
  line-height: 1.6;
}
.comment-attachments {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 6px;
}
.comment-attachment {
  font-size: 12px;
}
.comment-editor {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.comment-tools {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
/* 节点字段权限隐藏提示：在申请变量区下方以弱化文字提示已按权限隐藏部分字段 */
.field-hidden-hint {
  margin-top: 6px;
  font-size: 12px;
  color: #8c8c8c;
}
</style>
