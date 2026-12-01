// Criação e edição: a unidade é sempre a do parâmetro escolhido.
export function ligarUnidadePadrao() {
  const nome = document.querySelector('[data-parametro-nome]');
  const unidade = document.querySelector('[data-parametro-unidade]');
  if (!nome || !unidade) return;
  const atualizar = () => {
    unidade.value = nome.selectedOptions[0]?.dataset.unidade ?? '';
  };

  nome.addEventListener('change', atualizar);
  atualizar();
}

export function animarAcordeaoParametros() {
  const movimentoReduzido = window.matchMedia('(prefers-reduced-motion: reduce)');
  document.querySelectorAll('.parametros-accordion').forEach((acordeao) => {
    const estados = [...acordeao.querySelectorAll('details')].map((item) => ({
      item,
      cabecalho: item.querySelector('summary'),
      aberto: item.open,
      animacao: null,
    }));

    const atualizar = (estado, abrir) => {
      const { item, cabecalho } = estado;
      const inicio = item.getBoundingClientRect().height;
      estado.animacao?.cancel();
      estado.animacao = null;
      estado.aberto = abrir;
      item.classList.toggle('is-expanded', abrir);

      if (movimentoReduzido.matches) {
        item.open = abrir;
        item.style.overflow = '';
        return;
      }

      // Mantém o conteúdo renderizado até terminar a animação de fechamento.
      item.open = true;
      const borda = parseFloat(getComputedStyle(item).borderTopWidth) || 0;
      const fim = abrir ? item.getBoundingClientRect().height : cabecalho.getBoundingClientRect().height + borda;
      item.style.overflow = 'hidden';
      const animacao = item.animate(
        [{ height: `${inicio}px` }, { height: `${fim}px` }],
        { duration: 240, easing: 'cubic-bezier(0.2, 0, 0, 1)' },
      );
      estado.animacao = animacao;
      animacao.onfinish = () => {
        item.open = abrir;
        item.style.overflow = '';
        estado.animacao = null;
      };
    };

    estados.forEach((estado) => {
      // O fechamento do grupo anterior também precisa aguardar sua animação.
      estado.item.removeAttribute('name');
      estado.item.classList.add('is-animated');
      estado.item.classList.toggle('is-expanded', estado.aberto);
      estado.cabecalho.addEventListener('click', (evento) => {
        evento.preventDefault();
        const abrir = !estado.aberto;
        if (abrir) estados.filter((outro) => outro !== estado && outro.aberto)
          .forEach((outro) => atualizar(outro, false));
        atualizar(estado, abrir);
      });
    });
  });
}
