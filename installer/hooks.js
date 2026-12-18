function afterModule(ctx) {
  const product = ctx.app.name + ' ' + ctx.app.version;
  log(ctx.language === 'en'
    ? 'Prepared the installation files for ' + product + '.'
    : product + ' 설치 파일을 준비했습니다.');
}
