namespace Jandirus.Core.Npc;

/// <summary>
/// OS VILOES AVULSOS -- as "quests de viloes (fora das sagas)" do item 12 do playtest de 2026-10-10:
///
///   *"de tempos em tempos aparecem no planeta NPCs viloes; derrotar ou matar da karma positivo. Versao
///   minima: intervalo aleatorio, spawn em local valido (terra firme; reaproveite o spawn de NPCs se existir),
///   aviso para os jogadores do planeta, despawn depois de um tempo, limite de eventos simultaneos, forca e
///   karma configuraveis. Padrao: o karma vai para quem derrotou ou matou. Mantenha separado do sistema de
///   sagas."*
///
/// AQUI FICAM OS NUMEROS, todos com nome, e a conta do relogio. Quem poe o corpo no mundo, avisa o planeta e
/// paga o karma e o servidor (`GameServer.Viloes.cs`).
///
/// ============================ O QUE NAO E DAQUI ============================
///   * A FORCA do vilao e do MOLDE (`npcs.json`, molde <see cref="Molde"/>): o `bpRelativo` o faz nascer em
///     torno da media de BP dos jogadores VIVOS DO PLANETA onde ele aparece (1.0 = a media, +-15%), com o
///     `bpPiso` por baixo. Mudar a forca e editar aquelas duas linhas -- e dado, nao codigo. Quem conta a media
///     e o servidor (`GameServer.MediaDoPlaneta`): ate 2026-10-23 era a do servidor inteiro, e o dono mudou --
///     *"deveriam escalar com o poder do planeta atual e nao do server, galera novata tava apanhando mt"*.
///   * NAO E SAGA. O vilao e um molde do tipo <see cref="TipoDeNpc.Vilao"/>, sem estagios e sem roteiro: nada
///     aqui le ou escreve a cadeia de sagas, e um chefe de saga de pe no planeta nao impede nem atrasa um
///     vilao.
///   * O ORIGINAL NAO TEM ISTO. O que ha no DM de parecido e o karma por matar NPC hostil
///     (`gain_enemy_npc_kill_karma`, +5) e por derrubar chefe de saga (+30); o valor daqui fica entre os dois.
/// ===========================================================================
/// </summary>
public static class VilaoAvulso
{
	/// <summary>A chave geral. Desligada, nenhum vilao novo nasce (os que estao de pe seguem ate o prazo).</summary>
	public static bool Ligado = true;

	/// <summary>O molde do `npcs.json` que nasce. Tem que ser do tipo <see cref="TipoDeNpc.Vilao"/>.</summary>
	public const string Molde = "vilao_avulso";

	/// <summary>
	/// O INTERVALO ALEATORIO, por planeta com jogador: entre um vilao (nascido, derrotado ou ido embora) e o
	/// proximo passam de <see cref="IntervaloMinS"/> a <see cref="IntervaloMaxS"/> segundos.
	/// </summary>
	public const double IntervaloMinS = 12 * 60, IntervaloMaxS = 30 * 60;

	/// <summary>Quanto tempo o vilao fica antes de ir embora sozinho, se ninguem o derrotar.</summary>
	public const double DuracaoS = 10 * 60;

	/// <summary>Quantos eventos cabem ao mesmo tempo no servidor inteiro, e em cada planeta.</summary>
	public const int MaxSimultaneos = 3, MaxPorPlaneta = 1;

	/// <summary>O karma de quem derrota (nocauteia) OU mata o vilao. Positivo: e fazer o bem.</summary>
	public const int KarmaPorDerrotar = 10;

	/// <summary>
	/// (2026-10-25) ...E A REPUTACAO COM O PLANETA em que ele apareceu -- o dono: *"faca vencer viloes q aparecem no planeta ao serem
	/// derrotados alem de karma ganha reputacao com o planeta"*. 15 e o "amigavel" do planeta numa derrota so
	/// (`Reputacao.LimiarDeAmigavel`), e o "heroi" (50) depois de quatro; o chefe de saga, que e outra escala de ameaca, vale 100
	/// (`Reputacao.HeroiPorChefe`).
	/// </summary>
	public const double ReputacaoPorDerrotar = 15;

	/// <summary>
	/// A que distancia de um jogador o vilao aparece, em tiles: longe o bastante pra nao nascer em cima de
	/// ninguem, perto o bastante pra ser achado (a IA dele persegue quem entra em 20 tiles).
	/// </summary>
	public const float DistanciaMinTiles = 10, DistanciaMaxTiles = 30;

	/// <summary>
	/// (2026-10-23) DE ONDE E O VILAO QUE APARECE NUM MUNDO GERADO. O molde nao crava `racas` -- a raca dele e a de quem nasce no
	/// planeta (`Bercos.RacasNascidasEm`) --, e num mundo gerado NINGUEM nasce: a tabela do berco so conhece mapa feito a mao. A pool
	/// vazia estourava o sorteio (o `SorteioDeNpc.Sortear` recusa pool vazia, de proposito) DENTRO do tique dos viloes, a cada 12 a 30
	/// minutos, em todo mundo gerado com gente: o vilao nunca nascia la, e o resto daquele tique ficava pra tras.
	///
	/// Ele vem DE FORA: e o ALIEN, a raca sem lar do DM (os spawnpoints dela sao lugares de passagem -- ver `Bercos.PlanetaNatal`) e a
	/// de Zarbon, Dodoria, Cui e Appule (ele se veste com a armadura da tropa do Freeza, `RoupaDeNpc`). A raca e escolha minha; o MUNDO e
	/// do dono (2026-12-07, o pedido 313): *"faca q n tenha como spawnar villao aleatorio em planeta sem civilizacao"* -- so o mundo gerado
	/// COM CIVILIZACAO (e o Yardrat) recebe vilao (`GameServer.RecebeVilao`), e o povo sorteado de la tambem nao tem berco: o vilao
	/// continua forasteiro. Pra mudar a raca, e esta lista (raca que nao existe no `races.json` e pulada).
	/// </summary>
	public static readonly string[] RacasDoForasteiro = ["Alien"];

	/// <summary>
	/// DEFEITO INJETADO (bancada `--vilaoteste`): o vilao de mundo gerado volta a nascer sem raca -- a pool vazia e o sorteio que
	/// estoura, o jogo de antes de 2026-10-23. Lido pela propria linha que da a raca do forasteiro (`SorteioDeNpc.Sortear`). Falso em
	/// jogo, sempre.
	/// </summary>
	public static bool ForasteiroSemRacaDeTeste;

	/// <summary>O intervalo sorteado: <paramref name="sorteio"/> e um numero em [0,1).</summary>
	public static double ProximoIntervaloS(double sorteio) =>
		IntervaloMinS + (IntervaloMaxS - IntervaloMinS) * Math.Clamp(sorteio, 0, 1);

	/// <summary>Cabe mais um evento agora? As duas contas do limite, juntas.</summary>
	public static bool Cabe(int noServidor, int noPlaneta) => noServidor < MaxSimultaneos && noPlaneta < MaxPorPlaneta;

	/// <summary>
	/// (2026-12-11, o pedido 365) A FOLGA EM VOLTA DE UMA BASE DE JOGADOR, em tiles: o vilao nao nasce dentro da caixa dos blocos dela
	/// (<see cref="CaixasDasBases"/>) nem a menos disto da caixa. O dono: *"n deixe q viloes spawnem dentro da base de jogadores, eles
	/// so podem spawnar fora mas podem tentar invadir"*. Os 4 tiles sao escolha minha (a confirmar): o corpo nao nasce colado na parede,
	/// e a faixa de 10 a 30 tiles de quem esta no planeta continua a dele.
	/// </summary>
	public const int MargemDaBaseTiles = 4;

	/// <summary>
	/// (2026-12-11, o pedido 365) AS CAIXAS DAS BASES de uma zona. Os blocos (de QUALQUER conta: piso, parede, porta) que se tocam --
	/// pelo lado ou pela quina, a vizinhanca de 8 -- sao uma base, e cada base vira a caixa que a contem, as celulas das pontas
	/// inclusas. Um anel de paredes e UMA caixa, e o miolo sem piso dele fica dentro. Pura: so as celulas entram, e a ordem delas so
	/// muda a ordem das caixas.
	/// </summary>
	public static List<(int X0, int Y0, int X1, int Y1)> CaixasDasBases(IEnumerable<(int X, int Y)> celulas)
	{
		var todas = new List<(int X, int Y)>(celulas);
		var resto = new HashSet<(int X, int Y)>(todas);
		var caixas = new List<(int X0, int Y0, int X1, int Y1)>();
		var fila = new Queue<(int X, int Y)>();
		foreach ((int X, int Y) c in todas)
		{
			if (!resto.Remove(c)) continue;
			fila.Enqueue(c);
			int x0 = c.X, y0 = c.Y, x1 = c.X, y1 = c.Y;
			while (fila.Count > 0)
			{
				(int x, int y) = fila.Dequeue();
				x0 = Math.Min(x0, x);
				y0 = Math.Min(y0, y);
				x1 = Math.Max(x1, x);
				y1 = Math.Max(y1, y);
				for (int dy = -1; dy <= 1; dy++)
					for (int dx = -1; dx <= 1; dx++)
						if (resto.Remove((x + dx, y + dy))) fila.Enqueue((x + dx, y + dy));
			}
			caixas.Add((x0, y0, x1, y1));
		}
		return caixas;
	}

	/// <summary>
	/// (2026-12-11, o pedido 365) A CELULA CAI DENTRO DE ALGUMA CAIXA, com a folga de <paramref name="margem"/> tiles em volta (a borda
	/// da folga conta como dentro)?
	/// </summary>
	public static bool DentroDeBase(List<(int X0, int Y0, int X1, int Y1)> caixas, int cx, int cy, int margem)
	{
		foreach ((int x0, int y0, int x1, int y1) in caixas)
			if (cx >= x0 - margem && cx <= x1 + margem && cy >= y0 - margem && cy <= y1 + margem) return true;
		return false;
	}
}
