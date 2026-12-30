-- V021 清理同租户同设备重复在线会话
UPDATE sys_refresh_token
SET is_revoked = 1, revoked_at = CURRENT_TIMESTAMP
WHERE is_revoked = 0
  AND token_hash IN (
      SELECT refresh_token_hash FROM sys_online_session
      WHERE id NOT IN (
          SELECT MAX(id) FROM sys_online_session
          GROUP BY tenant_id, user_id, IFNULL(ip, ''), IFNULL(user_agent, '')
      )
  );

DELETE FROM sys_online_session
WHERE id NOT IN (
    SELECT MAX(id) FROM sys_online_session
    GROUP BY tenant_id, user_id, IFNULL(ip, ''), IFNULL(user_agent, '')
);
