<!--
  页面说明：系统管理 - 机器人通知测试页（src/LunarXanadu.Frontend/src/views/system/robot/index.vue）
  对应后端：Operations API 的机器人通知接口（获取机器人运行配置、按渠道发送测试消息）
  核心流程：页面加载机器人配置（Http 真实 Webhook 或 Log 模拟发送，以及钉钉/企业微信 Webhook 是否配置）；
           选择钉钉或企业微信渠道并填写消息内容后发送测试，页面展示后端返回的渠道、模式与结果描述。
-->
<template>
  <div>
    <!-- 机器人通知测试卡片：展示运行配置并提供渠道选择与测试消息发送 -->
    <a-card class="page-card" :bordered="false" title="机器人通知">
      <!-- 运行配置提示：告知当前是真实 Webhook 调用还是 Log 模拟发送，以及钉钉/企业微信 Webhook 是否已配置 -->
      <a-alert
        show-icon
        style="margin-bottom: 16px"
        :type="config.mode === 'Http' ? 'info' : 'warning'"
        :message="`当前模式：${config.mode === 'Http' ? '真实 Webhook 调用' : 'Log 模拟发送'}`"
        :description="`钉钉：${config.dingTalkConfigured ? '已配置 Webhook' : '未配置'}；企业微信：${config.weComConfigured ? '已配置 Webhook' : '未配置'}`"
      />
      <!-- 测试消息表单：选择机器人渠道（钉钉/企业微信）、填写消息内容并触发测试发送 -->
      <a-form layout="vertical">
        <a-form-item label="通知渠道">
          <a-radio-group v-model:value="form.channel">
            <a-radio-button value="dingtalk">钉钉机器人</a-radio-button>
            <a-radio-button value="wecom">企业微信机器人</a-radio-button>
          </a-radio-group>
        </a-form-item>
        <a-form-item label="消息内容">
          <a-textarea v-model:value="form.content" :rows="4" :maxlength="2000" placeholder="请输入要发送的测试消息" data-testid="robot-content" />
        </a-form-item>
        <a-button type="primary" :loading="sending" data-testid="robot-send" @click="handleSend">发送测试</a-button>
      </a-form>
      <!-- 发送结果提示：展示后端返回的渠道、运行模式与消息结果 -->
      <a-alert v-if="resultMessage" style="margin-top: 16px" type="success" show-icon :message="resultMessage" data-testid="robot-result" />
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：机器人通知配置读取与测试消息发送 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { getRobotConfig, testRobotNotify } from '../../../api/operations';

// 机器人运行配置：mode 为 Http（真实 Webhook）或 Log（模拟发送），并标记钉钉/企业微信 Webhook 是否已配置
const config = reactive({ mode: 'Log', dingTalkConfigured: false, weComConfigured: false });
// 测试消息表单：默认渠道钉钉，并预填一条测试文案
const form = reactive({ channel: 'dingtalk', content: 'LunarXanadu 测试消息' });
// 测试发送中标记：控制发送按钮 loading，防止重复提交
const sending = ref(false);
// 最近一次测试发送的结果描述（渠道、模式与返回消息），空串时不展示提示条
const resultMessage = ref('');

// 加载机器人运行配置并合并到 config；失败时保留默认 Log 配置不阻塞页面使用
async function loadConfig() {
  try { Object.assign(config, (await getRobotConfig()) || {}); } catch {}
}
// 发送测试消息：校验内容非空后按所选渠道调用后端通知接口，成功后展示结果，失败由拦截器提示
async function handleSend() {
  // 消息内容为空时直接提示并拦截请求
  if (!form.content.trim()) { message.warning('请输入消息内容'); return; }
  sending.value = true;
  resultMessage.value = '';
  try {
    // 提交渠道与 trim 后的文本内容，后端返回实际发送渠道、模式与消息结果
    const data = await testRobotNotify({ channel: form.channel, content: form.content.trim() });
    message.success('发送成功');
    resultMessage.value = `${data.channel}（${data.mode}）：${data.message}`;
  } catch {} finally { sending.value = false; }
}
// 页面挂载后加载机器人配置
onMounted(loadConfig);
</script>
