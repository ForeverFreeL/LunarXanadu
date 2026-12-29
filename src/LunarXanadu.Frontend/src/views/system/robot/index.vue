<template>
  <div>
    <a-card class="page-card" :bordered="false" title="机器人通知">
      <a-alert
        show-icon
        style="margin-bottom: 16px"
        :type="config.mode === 'Http' ? 'info' : 'warning'"
        :message="`当前模式：${config.mode === 'Http' ? '真实 Webhook 调用' : 'Log 模拟发送'}`"
        :description="`钉钉：${config.dingTalkConfigured ? '已配置 Webhook' : '未配置'}；企业微信：${config.weComConfigured ? '已配置 Webhook' : '未配置'}`"
      />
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
      <a-alert v-if="resultMessage" style="margin-top: 16px" type="success" show-icon :message="resultMessage" data-testid="robot-result" />
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { getRobotConfig, testRobotNotify } from '../../../api/operations';

const config = reactive({ mode: 'Log', dingTalkConfigured: false, weComConfigured: false });
const form = reactive({ channel: 'dingtalk', content: 'LunarXanadu 测试消息' });
const sending = ref(false);
const resultMessage = ref('');

async function loadConfig() {
  try { Object.assign(config, (await getRobotConfig()) || {}); } catch {}
}
async function handleSend() {
  if (!form.content.trim()) { message.warning('请输入消息内容'); return; }
  sending.value = true;
  resultMessage.value = '';
  try {
    const data = await testRobotNotify({ channel: form.channel, content: form.content.trim() });
    message.success('发送成功');
    resultMessage.value = `${data.channel}（${data.mode}）：${data.message}`;
  } catch {} finally { sending.value = false; }
}
onMounted(loadConfig);
</script>
