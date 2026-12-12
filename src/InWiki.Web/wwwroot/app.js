window.inwiki = {
  scrollToEnd: (element) => {
    if (element) element.scrollTop = element.scrollHeight;
  },
  // Minutes to add to UTC to get the browser's local time.
  utcOffsetMinutes: () => -new Date().getTimezoneOffset(),
};
