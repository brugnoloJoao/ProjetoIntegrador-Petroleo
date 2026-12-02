const modal = document.getElementById('normalizar-alerta');
if (modal) {
  const form = modal.querySelector('form');
  const erro = modal.querySelector('[data-normalizar-erro]');
  let alvo;
  let ocupado = false;
  let origem;
  document.addEventListener('click', (event) => {
    const botao = event.target.closest('[data-normalizar-alerta], [data-normalizar-ativo]');
    if (!botao || ocupado) return;
    event.preventDefault();
    origem = botao;
    const temOs = botao.dataset.normalizarTemOs === 'true';
    modal.querySelector('#normalizar-titulo').textContent = 'Encerrar falha simulada';
    modal.querySelector('[data-normalizar-aviso-os]').textContent = temOs
      ? 'Já existe uma OS vinculada. Ela continuará no status atual: encerrar a falha simulada não encerra nem cancela a OS e não retira o equipamento de manutenção.'
      : 'Se houver uma OS vinculada, ela continuará no status atual. Encerrar a falha simulada não encerra nem cancela a OS e não retira o equipamento de manutenção.';
    alvo = botao.dataset.normalizarAlerta
      ? { id: botao.dataset.normalizarAlerta } : { ativoId: botao.dataset.normalizarAtivo };
    modal.querySelector('[data-normalizar-descricao]').textContent = alvo.id
      ? `Deseja encerrar a falha simulada deste equipamento e marcar o alerta #${alvo.id} como Normalizado?`
      : 'Deseja encerrar a falha simulada e marcar todos os alertas em aberto deste equipamento como Normalizado?';
    erro.hidden = true;
    window.bootstrap.Modal.getOrCreateInstance(modal).show(botao);
  });
  modal.addEventListener('hide.bs.modal', (event) => { if (ocupado) event.preventDefault(); });
  modal.addEventListener('hidden.bs.modal', () => origem?.focus());
  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    if (ocupado || !alvo) return;
    ocupado = true;
    const botoes = [...modal.querySelectorAll('button')];
    botoes.forEach((botao) => { botao.disabled = true; });
    erro.hidden = true;
    try {
      const body = new URLSearchParams(new FormData(form));
      Object.entries(alvo).forEach(([chave, valor]) => body.set(chave, valor));
      const resposta = await fetch(form.action, { method: 'POST', body, headers: { Accept: 'application/json' } });
      if (resposta.redirected || !resposta.headers.get('content-type')?.includes('json')) throw new Error('Sua sessão pode ter expirado. Atualize a página e tente novamente.');
      const retorno = await resposta.json();
      if (!resposta.ok) throw new Error(retorno.mensagem || 'Não foi possível normalizar o alerta.');
      window.location.reload();
    } catch (error) {
      erro.textContent = error.message || 'Falha de conexão. Tente novamente.';
      erro.hidden = false;
      ocupado = false;
      botoes.forEach((botao) => { botao.disabled = false; });
    }
  });
}
