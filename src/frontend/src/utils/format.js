import dayjs from 'dayjs';

export function formatTime(value, pattern = 'YYYY-MM-DD HH:mm:ss') {
  if (!value) {
    return '-';
  }
  return dayjs(value).format(pattern);
}
