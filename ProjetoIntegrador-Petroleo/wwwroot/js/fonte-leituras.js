(() => {
  const painel = document.querySelector('[data-fonte-leituras]');
  if (!painel) return;
  let simulacao = painel.dataset.simulacao === 'true';
  const horario = valor => new Date(valor).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo' });
  async function atualizar() {
    try {
      const resposta = await fetch('/Simulador/Estado', { cache: 'no-store' });
      if (!resposta.ok || !resposta.headers.get('content-type')?.includes('json')) throw new Error();
      const dados = await resposta.json();
      if (simulacao !== dados.simulacao) {
        simulacao = dados.simulacao;
        window.dispatchEvent(new CustomEvent('petrosync:fonte-alterada'));
        const rotulo = document.querySelector('.simulator-state-label');
        if (rotulo) rotulo.textContent = simulacao ? 'Simulação ativa' : 'Dados da nuvem';
      }
      painel.classList.toggle('alert-warning', !simulacao && dados.desatualizada);
      painel.textContent = simulacao ? 'Fonte: simulação' :
        `Fonte: bancada ESP32 · ${dados.situacao}` +
        (dados.ultimaConsulta ? ` · Consulta: ${horario(dados.ultimaConsulta)}` : '') +
        (dados.ultimaLeitura ? ` · Medição: ${horario(dados.ultimaLeitura)}` : ' · Nenhuma medição recebida') +
        (dados.desatualizada ? ' · Aguardando dados atuais do sensor' : '');
    } catch {
      painel.textContent = 'Não foi possível verificar a fonte de dados. As últimas medições podem estar desatualizadas.';
    } finally {
      window.setTimeout(atualizar, 5000);
    }
  }
  atualizar();
})();
