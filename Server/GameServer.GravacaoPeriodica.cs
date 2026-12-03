using Godot;

namespace Jandirus.Server;

/// <summary>
/// ============================ A GRAVACAO PERIODICA EM FILA -- o pedido 243 do dono, 2026-11-23 ============================
/// *"as vezes tem uns problemas de lag quando tem umas 20 a 30 pessoas jogando (n e lag constante, e so as vezes)"*.
///
/// O QUE ERA: de dois em dois minutos o tique gravava TODO MUNDO de uma vez -- `foreach (pl in _players) Persistir(pl)` --, e cada
/// gravacao escreve a conta inteira (os tres personagens, JSON recuado) num arquivo temporario e o renomeia por cima. A thread do
/// jogo e uma so: com trinta jogadores sao trinta contas no MESMO tique, que ainda e o do bloco de 1 Hz e o do de 5 Hz. Medido em
/// 2026-11-23 na `--cargateste`, em cinco corridas com trinta jogadores (contas de 22 a 47 KB): 45,6 a 50,0 ms so de gravacao (1,4 a
/// 1,5 ms por conta: 0,1 escrevendo o JSON e 1,3 no disco), o tique inteiro em 53,7 a 58,2 ms e o maior buraco entre dois retratos
/// em 84 a 89 ms. Pela fila, o bloco de gravacao mais caro custa 2,3 a 4,0 ms e o buraco fica nos 40 a 43 ms de sempre. Com o disco
/// lento simulado (4 ms a mais por conta): 170 a 180 ms de tique contra 10 a 12.
///
/// A REGRA: a janela de dois minutos continua abrindo no mesmo tique (e as sagas sao gravadas nele, como sempre), mas ela so
/// ANOTA quem esta no jogo (<see cref="AbrirAGravacaoPeriodica"/>); dali em diante sai UM jogador por tique, pelo `Persistir` de
/// sempre, e nunca no tique de 5 Hz (<see cref="GravarOProximoDaFila"/>): trinta jogadores levam 36 tiques (1,2 s).
///
/// O QUE NAO MUDA: o que vai pro disco (e o `Persistir` de producao, com as recusas dele -- fundido, hospede do Neo Tuffle,
/// personagem consumido, limpeza em curso); a saida do jogo, a parada do servidor e o `AdminSalvarTudo`, que gravam na hora; os
/// dois minutos entre uma gravacao e outra do mesmo jogador.
///
/// O QUE SE PERDE: os jogadores deixam de ser gravados no mesmo instante -- entre o primeiro e o ultimo da fila passa ate ~1,2 s
/// com trinta. Uma troca entre dois jogadores (um item, zeni) feita nesse intervalo, depois de um ter sido gravado e antes de o
/// outro ser, fica pela metade no disco ate a gravacao seguinte: se o processo CAIR nesses dois minutos, o item volta com os dois
/// (ou com nenhum). Antes a janela era o tempo do proprio laco (dezenas de ms) -- e a mesma metade ja existia, e existe, com
/// quem sai do jogo (a saida grava na hora). A parada normal nao passa por aqui (`SalvarEParar` grava todos).
/// ==============================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// DEFEITO INJETADO (bancada `--cargateste`): a janela grava todos no mesmo tique -- o jogo de antes do pedido 243. Lido pelo
	/// <see cref="AbrirAGravacaoPeriodica"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool GravacaoDeTodosNoMesmoTiqueDeTeste;

	/// <summary>
	/// BOTAO DE BANCADA: a janela de gravacao abre no proximo tique (em jogo ela abre de dois em dois minutos) e o botao se
	/// desliga. Lido pelo `Tick()`. Falso em jogo, sempre.
	/// </summary>
	internal bool GravacaoPeriodicaJaDeTeste;

	/// <summary>Os ids de quem a janela anotou e ainda nao foi gravado, na ordem em que estavam no `_players`.</summary>
	private readonly Queue<int> _aGravar = new();

	/// <summary>Quantos esperam a vez na fila da gravacao periodica, e o id do ULTIMO da fila (0 = vazia) -- pra bancada.</summary>
	internal int NaFilaDaGravacaoDeTeste => _aGravar.Count;
	internal int UltimoDaFilaDeTeste => _aGravar.Count > 0 ? _aGravar.Last() : 0;

	/// <summary>
	/// AS CONTAS DA BANCADA DE CARGA sobre a fila, e so sobre ela (a gravacao por evento do jogo -- a morte, o desejo -- nao entra):
	/// quantos a ultima janela anotou, quantos a fila ja gravou, quantas vezes ela gravou dois no mesmo tique e quantas num tique
	/// de 5 Hz. As duas ultimas tem de ficar em zero.
	/// </summary>
	internal int AnotadosNaJanelaDeTeste, GravadosPelaFilaDeTeste, DoisDaFilaNoMesmoTiqueDeTeste, DaFilaNoTiqueDe5HzDeTeste;

	/// <summary>Quantas janelas de gravacao ja abriram nesta subida (as de dois minutos e as que a bancada pediu pelo botao).</summary>
	internal int JanelasAbertasDeTeste;
	private int _tiqueDaUltimaVezDaFila = -1;

	/// <summary>
	/// A JANELA ABRIU: anota o corpo de cada conexao que esta no mundo (`_byPeer`: sao os que o `Persistir` grava -- o corpo sem
	/// dono e o NPC nao tem conexao). Se a fila da janela passada ainda nao esvaziou -- so com mais de tres mil jogadores --, ela
	/// segue de onde estava e ninguem entra duas vezes.
	/// </summary>
	private void AbrirAGravacaoPeriodica()
	{
		JanelasAbertasDeTeste++;
		GravacaoPeriodicaJaDeTeste = false;
		if (GravacaoDeTodosNoMesmoTiqueDeTeste)
		{
			foreach (ServerPlayer pl in _players.Values) Persistir(pl);
			return;
		}
		if (_aGravar.Count > 0) return;
		foreach (ServerPlayer pl in _byPeer.Values) _aGravar.Enqueue(pl.Id);
		AnotadosNaJanelaDeTeste = _aGravar.Count;
	}

	/// <summary>
	/// UM POR TIQUE, fora do tique de 5 Hz (que ja carrega as fichas e, de segundo em segundo, o bloco de 1 Hz). Quem saiu do jogo
	/// esperando a vez nao conta: o `Drop` ja o gravou na saida, e a vez passa pro seguinte no mesmo tique. (O id de quem saiu pode
	/// ter sido reusado por outro corpo: o `Persistir` dele grava mais cedo quem tem conta e nao faz nada com quem nao tem.)
	/// </summary>
	private void GravarOProximoDaFila()
	{
		if (_aGravar.Count == 0 || _tickCount % TicksPorFicha == 0) return;
		while (_aGravar.TryDequeue(out int id))
		{
			if (!_players.TryGetValue(id, out ServerPlayer? pl)) continue;
			// O DISCO QUE FALHA (cheio, arquivo preso) NAO DERRUBA O TIQUE: o erro vai pro log, este jogador fica pra proxima janela e
			// os outros seguem. Sem isto cada jogador da fila levaria um tique embora, com o snapshot dele.
			try { Persistir(pl); }
			catch (Exception e) { GD.PushError($"[server] a gravacao periodica de {pl.Name} falhou (os outros seguem): {e.Message}"); }
			GravadosPelaFilaDeTeste++;
			if (_tickCount == _tiqueDaUltimaVezDaFila) DoisDaFilaNoMesmoTiqueDeTeste++;
			if (_tickCount % TicksPorFicha == 0) DaFilaNoTiqueDe5HzDeTeste++;
			_tiqueDaUltimaVezDaFila = _tickCount;
			return;
		}
	}
}
