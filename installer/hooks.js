function afterModule(ctx) {
  const product = ctx.app.name + ' ' + ctx.app.version;
  switch (ctx.language) {
    case 'ko': log(product + ' 설치 파일을 준비했습니다.'); break;
    case 'ja': log(product + ' のインストール ファイルを準備しました。'); break;
    default: log('Prepared the installation files for ' + product + '.');
  }
}
