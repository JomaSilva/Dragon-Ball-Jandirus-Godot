using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DO NOCAUTE E DA TECLA DE REVERTER (`--reverterteste`) -- os itens 7 e 8 do playtest de 2026-10-10:
///
///   7. *"Nocaute reseta o ki: ao ser nocauteado, se o ki estiver acima de 100%, ele volta para 100%. Com 100%
///      ou menos, nada muda."*
///   8. *"Botao de reverter/liberar. Ki acima de 100%: libera o excedente e o ki volta para 100%; tem
///      prioridade, mesmo se estiver transformado. Ki em 100% ou menos e transformado: volta para o estagio
///      anterior da linha (ex.: SSJ2 -> SSJ); sem estagio anterior, volta para a base. Ki em 100% ou menos e na
///      forma base: nao faz nada."*
///
/// No PRIMEIRO LOGIN de um Saiyajin, e pelos funis de producao: o nocaute e o `CombatState.Nocautear` (o
/// funil unico), a tecla e a `ReverterOuLiberar` que o pacote da tecla X chama, e o tanque anda pelo
/// `TickDaCarga`. Quatro defeitos injetados -- o nocaute que guarda a sobrecarga, a tecla que nao libera, a
/// tecla que salta ao piso -- e o "voltar ao normal" da aba de formas conferido como o que NAO mudou.
///
/// (2026-11-28, o pedido 263) E O BLOCO 9: no meio da cena de ESTREIA de uma forma a tecla nao faz nada -- o dono: *"Ignorar o X"*.
/// O corpo entra em cena pelo funil de toda subida, o tempo passa pelo tique de verdade, e as guardas dizem ate onde a regra vai: so a
/// cena que ainda prende, e -- desde o pedido 264, *"Sim, em toda cena"* -- toda cena de forma: a cheia, a encurtada, a do Oozaru
/// e a que o recuo do proprio X abre.
///
/// (2026-11-29, o pedido 267) E O BLOCO 10: no meio de uma cena de transformacao o C DUPLO e a TECLA DE FORMA tambem nao fazem nada -- o
/// dono: *"Ignorar, como o X"*. Os dois entram pela porta do pacote de cada um (o `SubirPeloCDuplo` que o despacho chama, e o verbo
/// `forma`), no palco do bloco 9; as guardas dizem ate onde a regra vai: so a cena de transformacao que ainda prende, e so o gesto de
/// quem joga -- a subida que o servidor decide por conta propria (a IA, o trailer) continua como era.
///
/// (2026-11-29, o pedido 268) E O GESTO IGNORADO AVISA, UMA VEZ POR CENA -- o dono: *"Mostrar a frase"*. As reguas dos blocos 9 e 10 que
/// cobravam silencio no toque ignorado passam a cobrar a frase no PRIMEIRO de cada cena, e o bloco 11 mede o resto: um aviso por cena,
/// a cena seguinte avisa de novo, e passada a cena nenhum aviso.
/// (A revisao do mesmo dia) E as cenas que DEVOLVEM o aviso sem um anuncio da base no meio -- a estreia que nasce por cima de outra cena
/// e a segunda cena da fera --, a recusa de quem perdeu as redeas (que vem antes do aviso, e nao o gasta) e o ingles da frase.
///
///     Godot --headless --path . --host --rede 7995 --reverterteste --raca Saiyan --conta bancada_reverter --nome Recuo
/// </summary>
public partial class GameServer
{
	private bool _reverterDeTeste;

	private void RodarBancadaDoReverter(ServerPlayer pl)
	{
		GD.Print("\n[reverter] ================ O NOCAUTE E A TECLA DE REVERTER / LIBERAR (playtest, 2026-10-10) ================");
		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"[reverter]   OK    {nome}"); }
			else { falhou++; GD.PrintErr($"[reverter]   FALHA {nome}   [{detalhe}]"); }
		}

		Fighter f = pl.Ficha;
		EstadoDeForma est = pl.Forma;

		// ============================ O HOST VOLTA COMO ESTAVA ============================
		double kiDeAntes = f.Ki, vigorDeAntes = f.stamina;
		string formaDeAntes = est.Atual;
		HashSet<int> liberadasDeAntes = [.. est.Liberadas], estreiasDeAntes = [.. est.EstreiaVista];
		bool? gradesDeAntes = est.GradesLigados;
		double maestriaDoSsj1DeAntes = est.Maestria.De(Catalogo.IdSsj1);
		double maestriaDoSsj2DeAntes = est.Maestria.De("ssj2"), bpDeAntes = f.BP;

		string Forma() => est.Atual;
		double Razao() => f.Ki / Math.Max(f.MaxKi, 1e-9);

		// POE O CORPO NUMA FORMA, tendo ESTADO em cada degrau do caminho -- e o que "subiu a escada" deixa
		// escrito. A cena e zerada porque a bancada nao espera cinematica: o que se mede e o destino.
		void Subir(params string[] caminho)
		{
			est.Entrar(Catalogo.IdBase);
			foreach (string id in caminho) est.Entrar(id);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
		}
		List<string> ApertarX()
		{
			pl.CenaSegundos = 0;
			return Ouvir(() => ReverterOuLiberar(pl));
		}

		try
		{
			Checa("(montagem) o host tem escada de formas (e um Saiyajin)", TemEscada(pl), pl.Race);

			// =====================================================================
			GD.Print("[reverter] -- 7) o nocaute dispersa a sobrecarga --");
			// =====================================================================
			Subir();
			f.Ki = f.MaxKi * 1.3;
			pl.Combate.Nocautear(12);
			Checa("**NOCAUTEADO ACIMA DE 100%, O KI VOLTA PRA 100%**", f.KO && Math.Abs(Razao() - 1) < 1e-9, $"{Razao():P0}");

			double maior = 0;
			for (int i = 0; i < 120; i++) { TickDaCarga(pl, 0.1); maior = Math.Max(maior, Razao()); }
			Checa("...e os 12 s no chao passam sem o Ki subir de novo acima de 100% (o tique da carga, 120 vezes)",
				  maior <= 1 + 1e-9, $"pico {maior:P1}");
			pl.Combate.Levantar();

			f.Ki = f.MaxKi * 0.8;
			pl.Combate.Nocautear(12);
			Checa("COM 100% OU MENOS, NADA MUDA: quem cai a 80% continua a 80%", Math.Abs(Razao() - 0.8) < 1e-9, $"{Razao():P0}");
			pl.Combate.Levantar();

			CombatState.NocauteGuardaASobrecargaDeTeste = true;
			try
			{
				f.Ki = f.MaxKi * 1.3;
				pl.Combate.Nocautear(12);
				Checa("(defeito injetado: o nocaute nao mexe no Ki) quem cai a 130% continua a 130% -- o jogo de antes",
					  Math.Abs(Razao() - 1.3) < 1e-9, $"{Razao():P0}");
			}
			finally { CombatState.NocauteGuardaASobrecargaDeTeste = false; }
			pl.Combate.Levantar();
			f.Ki = f.MaxKi;

			// =====================================================================
			GD.Print("[reverter] -- 8) a tecla: primeiro libera, depois recua um estagio, e na base nao faz nada --");
			// =====================================================================
			Subir("ssj1", "ssj2");
			Checa("(montagem) o corpo esta em SSJ2, tendo passado pelo SSJ1", Forma() == "ssj2" && est.JaViuAEstreia("ssj1"), Forma());

			f.Ki = f.MaxKi * 1.3;
			List<string> falas = ApertarX();
			Checa("**KI ACIMA DE 100%: O TOQUE LIBERA O EXCEDENTE** e o Ki volta pra 100%", Math.Abs(Razao() - 1) < 1e-9, $"{Razao():P0}");
			Checa("...com PRIORIDADE: transformado, a forma nao se mexe neste toque", Forma() == "ssj2", Forma());
			Checa("...e o jogador e avisado", Disse(falas, "libera"), Ultimos(falas));

			falas = ApertarX();
			Checa("**KI EM 100%, TRANSFORMADO: VOLTA UM ESTAGIO** (SSJ2 -> SSJ)", Forma() == "ssj1", Forma());
			Checa("...e o Ki nao se mexe nesse toque", Math.Abs(Razao() - 1) < 1e-9, $"{Razao():P0}");
			Checa("...e ele diz pra onde recuou", Disse(falas, "recua"), Ultimos(falas));

			falas = ApertarX();
			Checa("PRIMEIRO ESTAGIO DA LINHA: o toque seguinte volta pra BASE", Forma() == Catalogo.IdBase, Forma());

			falas = ApertarX();
			Checa("**NA BASE, COM 100% OU MENOS: NADA** -- nem forma, nem Ki, nem aviso",
				  Forma() == Catalogo.IdBase && Math.Abs(Razao() - 1) < 1e-9 && falas.Count == 0, Ultimos(falas));

			f.Ki = f.MaxKi * 1.2;
			falas = ApertarX();
			Checa("na base e ACIMA de 100%: libera do mesmo jeito (a regra 1 nao olha a forma)",
				  Math.Abs(Razao() - 1) < 1e-9 && Forma() == Catalogo.IdBase && Disse(falas, "libera"), $"{Razao():P0}");

			// ---- os dois defeitos da tecla
			Subir("ssj1", "ssj2");
			f.Ki = f.MaxKi * 1.3;
			ReverterNaoLiberaDeTeste = true;
			try
			{
				ApertarX();
				Checa("(defeito injetado: a tecla nao libera) a 130% o toque DESCE A FORMA e o Ki continua acima de 100% -- o jogo de antes",
					  Forma() != "ssj2" && Razao() > 1.29, $"{Forma()}, {Razao():P0}");
			}
			finally { ReverterNaoLiberaDeTeste = false; }

			Subir("ssj1", "ssj2");
			f.Ki = f.MaxKi;
			ReverterVaiAoPisoDeTeste = true;
			try
			{
				ApertarX();
				Checa("(defeito injetado: a tecla salta ao piso) do SSJ2 o toque cai direto na BASE -- o jogo de antes",
					  Forma() == Catalogo.IdBase, Forma());
			}
			finally { ReverterVaiAoPisoDeTeste = false; }

			// =====================================================================
			GD.Print("[reverter] -- 8) qual e o \"estagio anterior\" --");
			// =====================================================================
			Subir("ssj1", "ssj2", "ssj3");
			ApertarX();
			Checa("SSJ3 -> SSJ2", Forma() == "ssj2", Forma());

			est.GradesLigados = true;
			Subir("ssj1", "grade2", "grade3");
			ApertarX();
			Checa("o GRADE e ramo lateral: do Grade 3 volta-se ao SSJ1 (o tronco), e nao ao Grade 2", Forma() == "ssj1", Forma());
			est.GradesLigados = gradesDeAntes;

			// RECUAR NAO ENSINA FORMA: o corpo chega ao SSJ4 pelo Oozaru Dourado (a forma e escrita direto,
			// como o `GameServer.Oozaru` faz) conhecendo so o SSJ1.
			est.Liberadas.Clear();
			est.EstreiaVista.Clear();
			Subir("ssj1");
			est.Liberar("ssj4");
			est.Atual = "ssj4";
			AplicarForma(pl);
			ApertarX();
			Checa("**RECUAR NAO ENSINA FORMA**: do SSJ4, quem so conhece o SSJ1 cai no SSJ1 -- sem passar pelo SSJ3 nem pelo SSJ2",
				  Forma() == "ssj1" && !est.Despertou("ssj3") && !est.Despertou("ssj2"),
				  $"{Forma()}; ssj3 liberado={est.Despertou("ssj3")}, ssj2 liberado={est.Despertou("ssj2")}");

			est.Liberadas.Clear();
			est.EstreiaVista.Clear();
			est.Entrar(Catalogo.IdBase);
			est.Liberar("ssj4");
			est.Atual = "ssj4";
			AplicarForma(pl);
			ApertarX();
			Checa("...e quem nao conhece degrau nenhum abaixo volta pra BASE", Forma() == Catalogo.IdBase, Forma());

			// =====================================================================
			GD.Print("[reverter] -- o que NAO mudou --");
			// =====================================================================
			Subir("ssj1", "ssj2", "ssj3");
			pl.CenaSegundos = 0;
			Verbo(pl, "forma", Catalogo.IdBase);
			Checa("escolher BASE na aba de formas continua indo direto ao normal (o pedido la e outro)", Forma() == Catalogo.IdBase, Forma());

			Subir("ssj1", "ssj2", "ssj3");
			pl.CenaSegundos = 0;
			Transformar(pl, subir: false);
			Checa("...e o `Transformar(subir: false)` da IA tambem (o `DescerForma` do cerebro)", Forma() == Catalogo.IdBase, Forma());

			// =====================================================================
			GD.Print("[reverter] -- 9) no meio de uma cena de TRANSFORMACAO o X nao faz nada (263: \"Ignorar o X\"; 264: \"Sim, em toda cena\") --");
			// =====================================================================
			// O corpo entra em cena pelo FUNIL de toda subida (`EntrarNaForma`: o do C, o da tecla de forma e o do mestre), que anuncia a
			// forma e marca a cena (`MarcarCena`). E o X e apertado SEM soltar a cena: o `ApertarX` de cima zera o prazo antes de cada
			// toque (a bancada de 2026-10-10 nao assistia cinematica), e esconderia a tranca.
			// (2026-11-29, o pedido 268) O AVISO DO GESTO IGNORADO: o que o servidor diz a quem aperta, no primeiro toque ignorado de cada cena
			const string NaoTerminou = "a transformação ainda não terminou.";
			bool SoOAviso(List<string> falas) => falas.Count == 1 && falas[0] == NaoTerminou;
			FormaDef ssj1 = Catalogo.Def(Catalogo.IdSsj1)!;
			double presoNaEstreia = Cinematicas.NoDegrau(ssj1, DegrauDeCena.Estreia)!.SegundosPreso;
			double presoNaCurta = Cinematicas.NoDegrau(ssj1, DegrauDeCena.Curta)!.SegundosPreso;
			(List<string> Falas, int Anuncios, int Descidas) XNaCena()
			{
				var anuncios = new List<(int Quem, string De, string Para, DegrauDeCena Degrau)>();
				var gestos = new List<(int Quem, byte Gesto)>();
				EscutaDeAnuncios = anuncios;
				EscutaDeGestos = gestos;
				try
				{
					List<string> falas = Ouvir(() => ReverterOuLiberar(pl));
					return (falas, anuncios.Count(a => a.Quem == pl.Id),
							gestos.Count(g => g.Quem == pl.Id && g.Gesto == (byte)Jandirus.Net.Protocol.GestoDoCorpo.Descer));
				}
				finally { EscutaDeAnuncios = null; EscutaDeGestos = null; }
			}
			// DA BASE PRO SUPER SAIYAJIN PELO FUNIL. `estreia`: a PRIMEIRA vez (a cena cheia, a que tem a cutscene) ou a segunda, com 10%
			// de maestria (a cena ENCURTADA). Devolve o degrau que o servidor anunciou.
			DegrauDeCena EntrarNoSsj1(bool estreia)
			{
				est.Entrar(Catalogo.IdBase);
				AplicarForma(pl);
				pl.CenaSegundos = 0;
				if (estreia) est.EstreiaVista.Remove(Catalogo.Rede(Catalogo.IdSsj1));
				else est.EstreiaVista.Add(Catalogo.Rede(Catalogo.IdSsj1));
				est.Maestria.Por(Catalogo.IdSsj1, estreia ? 0 : 10);
				f.Ki = f.MaxKi;
				var anuncios = new List<(int Quem, string De, string Para, DegrauDeCena Degrau)>();
				EscutaDeAnuncios = anuncios;
				try { EntrarNaForma(pl, ssj1); }
				finally { EscutaDeAnuncios = null; }
				f.Ki = f.MaxKi;
				return anuncios.LastOrDefault(a => a.Quem == pl.Id && a.Para == Catalogo.IdSsj1).Degrau;
			}
			// O TEMPO DA CENA PASSA PELO TIQUE DE VERDADE, de 0,1 em 0,1 s. Devolve quantos tiques andou.
			int Passar(double segundos)
			{
				int n = 0;
				for (; n < 3000 && pl.CenaSegundos > 0 && n * 0.1 < segundos - 1e-9; n++) TickDaForma(pl, 0.1);
				return n;
			}

			// ---- 9a. no meio da estreia o X nao faz nada
			DegrauDeCena degrau = EntrarNoSsj1(estreia: true);
			Checa("(montagem) pelo funil de toda subida o corpo entra na ESTREIA do Super Saiyajin: o anuncio diz `Estreia`, e os dois prazos -- "
				  + "o da cena e o da transformacao -- nascem iguais, no tempo que o roteiro prende",
				  Forma() == Catalogo.IdSsj1 && degrau == DegrauDeCena.Estreia && presoNaEstreia > 10
				  && pl.CenaSegundos == presoNaEstreia && pl.FormaSegundos == presoNaEstreia,
				  $"{Forma()}, {degrau}; cena {pl.CenaSegundos:0.##} s, prazo {pl.FormaSegundos:0.##} s (o roteiro prende {presoNaEstreia:0.##} s)");
			Passar(4);
			double cenaAos4 = pl.CenaSegundos, kiAos4 = f.Ki;
			Checa("(o pedido 263) OS DOIS PRAZOS ANDAM JUNTOS: aos 4 s da cena o da estreia e igual ao dela",
				  cenaAos4 > 0 && cenaAos4 < presoNaEstreia && pl.FormaSegundos == cenaAos4,
				  $"cena {cenaAos4:0.##} s, prazo {pl.FormaSegundos:0.##} s (nasceram em {presoNaEstreia:0.##} s)");
			var x = XNaCena();
			Checa("(o pedido 263) **NO MEIO DA CENA DE ESTREIA O X NAO FAZ NADA**: aos 4 s a forma continua o Super Saiyajin e o prazo da cena nao "
				  + "se mexe", Forma() == Catalogo.IdSsj1 && cenaAos4 > 0 && pl.CenaSegundos == cenaAos4,
				  $"{Forma()}; cena {cenaAos4:0.##} -> {pl.CenaSegundos:0.##} s");
			Checa("(o pedido 263) ...e NADA SAI DO SERVIDOR: nenhuma forma anunciada, nenhum som de descer, so o aviso do pedido 268, e o Ki onde estava",
				  x.Anuncios == 0 && x.Descidas == 0 && SoOAviso(x.Falas) && f.Ki == kiAos4,
				  $"{x.Anuncios} anuncio(s), {x.Descidas} descida(s), Ki {kiAos4:0.#} -> {f.Ki:0.#} | {Ultimos(x.Falas)}");
			// (2026-11-29, o pedido 268) O TOQUE DE BAIXO E O SEGUNDO IGNORADO DESTA CENA: o aviso ja saiu no de cima, e o silencio dele e o
			// "uma vez por cena" do X
			f.Ki = f.MaxKi * 1.3;
			x = XNaCena();
			Checa("(o pedido 263) ...NEM ACIMA DE 100%: no meio da estreia o excedente nao e liberado (a regra 1 da tecla vem depois) -- e, "
				  + "sendo o SEGUNDO toque ignorado da mesma cena, nem o aviso do pedido 268 se repete",
				  Math.Abs(Razao() - 1.3) < 1e-9 && Forma() == Catalogo.IdSsj1 && x.Descidas == 0 && x.Falas.Count == 0,
				  $"{Forma()}, {Razao():P0} | {Ultimos(x.Falas)}");
			f.Ki = f.MaxKi;

			// O CONTRA-EXEMPLO: o jogo de antes nao tinha o prazo da estreia. Com ele zerado na mao, o MESMO toque, no meio de outra estreia...
			EntrarNoSsj1(estreia: true);
			Passar(4);
			pl.FormaSegundos = 0;
			x = XNaCena();
			Checa("(o jogo de antes: sem o prazo da estreia) o mesmo toque, no meio da mesma cena, DERRUBA a forma e solta o corpo no servidor "
				  + "-- o que a sonda do pedido 262 mediu: o cliente seguia a cena inteira e vestia o Super Saiyajin no fim, com o servidor na base",
				  Forma() == Catalogo.IdBase && !EmCena(pl) && x.Anuncios == 1 && x.Descidas == 1,
				  $"{Forma()}, cena {pl.CenaSegundos:0.##} s, {x.Anuncios} anuncio(s), {x.Descidas} descida(s)");

			// ---- 9b. a tranca vale ate o ultimo instante da cena, e passada ela o X volta a valer
			EntrarNoSsj1(estreia: true);
			int tiques = 0;
			for (; tiques < 3000 && pl.CenaSegundos > 0.35; tiques++) TickDaForma(pl, 0.1);
			double restava = pl.CenaSegundos;
			x = XNaCena();
			Checa("(o pedido 263) ...ATE O ULTIMO INSTANTE: a tres decimos de segundo do fim da cena o X ainda nao faz nada",
				  restava > 0 && restava <= 0.35 && Forma() == Catalogo.IdSsj1 && x.Anuncios == 0 && x.Descidas == 0,
				  $"restavam {restava:0.##} s de cena e {pl.FormaSegundos:0.##} s de estreia; {Forma()}, {x.Anuncios} anuncio(s)");
			tiques += Passar(3000);
			Checa("(o pedido 263) A TRANCA DO X ACABA COM A CENA: os dois prazos chegam a zero no MESMO tique, no tempo que o roteiro prende, e a "
				  + "forma fica", pl.CenaSegundos == 0 && pl.FormaSegundos == 0 && Math.Abs(tiques * 0.1 - presoNaEstreia) < 0.15 && Forma() == Catalogo.IdSsj1,
				  $"{tiques} tiques de 0,1 s (o roteiro prende {presoNaEstreia:0.##} s); cena {pl.CenaSegundos:0.##} s, prazo {pl.FormaSegundos:0.##} s; {Forma()}");
			f.Ki = f.MaxKi * 1.3;
			x = XNaCena();
			Checa("(o pedido 263) ...e PASSADA A CENA O X VOLTA A SER O DE SEMPRE: acima de 100% libera o excedente, e a forma nao se mexe",
				  Forma() == Catalogo.IdSsj1 && Math.Abs(Razao() - 1) < 1e-9 && x.Descidas == 1 && Disse(x.Falas, "libera"),
				  $"{Forma()}, {Razao():P0} | {Ultimos(x.Falas)}");
			x = XNaCena();
			Checa("(o pedido 263) ...e com 100% recua: do Super Saiyajin pra base, com o anuncio e o som de descer",
				  Forma() == Catalogo.IdBase && x.Anuncios == 1 && x.Descidas == 1, $"{Forma()}, {x.Anuncios} anuncio(s), {x.Descidas} descida(s)");

			// ---- 9c. (2026-11-28, o pedido 264) a cena ENCURTADA tambem cala o X -- o dono: "Sim, em toda cena"
			degrau = EntrarNoSsj1(estreia: false);
			Checa("(montagem) da SEGUNDA vez, com 10% de maestria, a cena e a ENCURTADA: prende o corpo, e o prazo da transformacao nasce com o dela",
				  Forma() == Catalogo.IdSsj1 && degrau == DegrauDeCena.Curta && presoNaCurta > 0 && pl.CenaSegundos == presoNaCurta
				  && pl.FormaSegundos == presoNaCurta,
				  $"{Forma()}, {degrau}; cena {pl.CenaSegundos:0.##} s (o roteiro curto prende {presoNaCurta:0.##} s), prazo {pl.FormaSegundos:0.##} s");
			Passar(2);
			double curtaAos2 = pl.CenaSegundos;
			x = XNaCena();
			Checa("(o pedido 264) **NA CENA ENCURTADA O X TAMBEM NAO FAZ NADA** (o dono: 'Sim, em toda cena'): aos 2 s a forma continua o Super "
				  + "Saiyajin, o prazo da cena nao se mexe e nada sai do servidor alem do aviso",
				  Forma() == Catalogo.IdSsj1 && curtaAos2 > 0 && pl.CenaSegundos == curtaAos2 && x.Anuncios == 0 && x.Descidas == 0 && SoOAviso(x.Falas),
				  $"{Forma()}; cena {curtaAos2:0.##} -> {pl.CenaSegundos:0.##} s, {x.Anuncios} anuncio(s), {x.Descidas} descida(s) | {Ultimos(x.Falas)}");
			// (cada regua monta a cena dela: no jogo de antes o toque de cima ja tinha derrubado a forma)
			EntrarNoSsj1(estreia: false);
			int tiquesDaCurta = Passar(3000);
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 264) ...e PASSADA A CENA CURTA O X RECUA como sempre: pra base, com o anuncio e o som de descer",
				  Math.Abs(tiquesDaCurta * 0.1 - presoNaCurta) < 0.15 && Forma() == Catalogo.IdBase && x.Anuncios == 1 && x.Descidas == 1,
				  $"{tiquesDaCurta} tiques de 0,1 s (o roteiro curto prende {presoNaCurta:0.##} s); {Forma()}, {x.Anuncios} anuncio(s), {x.Descidas} descida(s)");
			// A INSTANTANEA (50% de maestria ou mais) nao tem cena: nao ha o que calar
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			est.EstreiaVista.Add(Catalogo.Rede(Catalogo.IdSsj1));
			est.Maestria.Por(Catalogo.IdSsj1, 60);
			f.Ki = f.MaxKi;
			EntrarNaForma(pl, ssj1);
			f.Ki = f.MaxKi;
			bool semCena = !EmCena(pl) && pl.FormaSegundos == 0 && Forma() == Catalogo.IdSsj1;
			x = XNaCena();
			Checa("(o pedido 264) (guarda) A TRANSFORMACAO INSTANTANEA (50% de maestria ou mais) NAO TEM CENA: o X recua na hora",
				  semCena && Forma() == Catalogo.IdBase && x.Anuncios == 1, $"sem cena {semCena}; {Forma()}, {x.Anuncios} anuncio(s)");

			// ---- 9d. o prazo da transformacao nao vaza pra cena de outro dono
			// (a fusao, o bio e a saga do Majin prendem o corpo escrevendo o prazo da cena direto, sem passar pelo `MarcarCena`)
			EntrarNoSsj1(estreia: true);
			Passar(3000);
			pl.CenaSegundos = 5;
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 263) ACABADA A ESTREIA, A CENA DE OUTRO DONO NAO CALA O X: com o corpo preso por um prazo escrito por fora (como a "
				  + "fusao, o bio e a saga do Majin fazem), o toque recua como sempre", Forma() == Catalogo.IdBase && x.Anuncios == 1,
				  $"{Forma()}, prazo {pl.FormaSegundos:0.##} s");

			EntrarNoSsj1(estreia: true);
			Passar(4);
			pl.CenaSegundos = 0;   // a cena solta por fora no meio da estreia (os palcos de bancada fazem isto a cada passo)
			double estreiaAntesDoToque = pl.FormaSegundos;
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 263) SO A CENA QUE AINDA PRENDE CALA O X: com o prazo da cena zerado por fora no meio da estreia, o toque recua na hora",
				  estreiaAntesDoToque > 0 && Forma() == Catalogo.IdBase && x.Anuncios == 1,
				  $"{Forma()}; a transformacao ainda contava {estreiaAntesDoToque:0.##} s antes do toque");

			EntrarNoSsj1(estreia: true);
			Passar(4);
			pl.CenaSegundos = 0;
			TickDaForma(pl, 0.1);
			double estreiaUmTiqueDepois = pl.FormaSegundos;
			pl.CenaSegundos = 5;   // ...e outra cena, de outro dono, logo em seguida
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 263) ...e O PRAZO DA TRANSFORMACAO NUNCA PASSA DO DA CENA: solta por fora, um tique depois ele tambem e zero, e a cena de "
				  + "outro dono que vier em seguida nao herda a tranca", estreiaUmTiqueDepois == 0 && Forma() == Catalogo.IdBase && x.Anuncios == 1,
				  $"prazo {estreiaUmTiqueDepois:0.##} s um tique depois; {Forma()}, {x.Anuncios} anuncio(s)");

			EntrarNoSsj1(estreia: true);
			Passar(4);
			pl.CenaSegundos = presoNaEstreia + 10;   // outro dono ESTICA a cena no meio da estreia (a fusao escreve o maior dos dois prazos)
			Passar(6);
			x = XNaCena();
			bool semEfeitoNaEstreia = Forma() == Catalogo.IdSsj1 && x.Anuncios == 0 && pl.FormaSegundos > 0;
			Passar(presoNaEstreia - 10 + 0.5);   // o resto do tempo da estreia, e meio segundo
			double estreiaNoFim = pl.FormaSegundos, cenaNoFim = pl.CenaSegundos;
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 263) A CENA QUE OUTRO DONO ESTICA NAO ESTICA A TRANCA DO X: enquanto o tempo da estreia dura o X continua sem efeito, e "
				  + "acabado ele o toque recua -- com o corpo ainda preso pela cena esticada",
				  semEfeitoNaEstreia && estreiaNoFim == 0 && cenaNoFim > 5 && Forma() == Catalogo.IdBase && x.Anuncios == 1,
				  $"sem efeito aos 10 s da estreia {semEfeitoNaEstreia}; no fim dela a estreia em {estreiaNoFim:0.##} s e a cena em {cenaNoFim:0.##} s; {Forma()}");
			pl.CenaSegundos = 0;

			EntrarNoSsj1(estreia: true);
			Passar(4);
			Reverter(pl, "bancada: a forma cai no meio da estreia.");
			Checa("(o pedido 263) A FORMA QUE CAI POR OUTRO CAMINHO no meio da estreia (o `Reverter` do nocaute e do admin) leva os dois prazos "
				  + "juntos", Forma() == Catalogo.IdBase && pl.CenaSegundos == 0 && pl.FormaSegundos == 0,
				  $"{Forma()}, cena {pl.CenaSegundos:0.##} s, prazo {pl.FormaSegundos:0.##} s");

			// ---- 9e. (2026-11-28, o pedido 264) a cena do Oozaru tambem e cena de transformacao
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			VirarFera(pl, FormaOozaru.Regular);
			double cenaDaFera = pl.CenaSegundos, prazoDaFera = pl.FormaSegundos;
			f.Ki = f.MaxKi * 1.3;
			x = XNaCena();
			Checa("(o pedido 264) NA CENA DO OOZARU O X TAMBEM NAO FAZ NADA: com o corpo preso pela cena da fera, nem o excedente de Ki e liberado",
				  pl.Oozaru == FormaOozaru.Regular && cenaDaFera > 0 && prazoDaFera == cenaDaFera && Math.Abs(Razao() - 1.3) < 1e-9
				  && x.Descidas == 0 && SoOAviso(x.Falas),
				  $"fera {pl.Oozaru}; a cena prende {cenaDaFera:0.##} s, prazo {prazoDaFera:0.##} s; {Razao():P0}, {x.Descidas} descida(s) "
				  + $"| {Ultimos(x.Falas)}");
			// (a cena da fera prende o corpo com a ESCADA NA BASE: o prazo da transformacao tem de descer ANTES do retorno do `NaBase`)
			int tiquesDaFera = Passar(3000);
			Checa("(o pedido 264) ...e A TRANCA DO X ACABA COM A CENA DA FERA: com a escada na base, os dois prazos chegam a zero no mesmo "
				  + "tique, no tempo que a cena prende",
				  pl.CenaSegundos == 0 && pl.FormaSegundos == 0 && Math.Abs(tiquesDaFera * 0.1 - cenaDaFera) < 0.15 && pl.Oozaru == FormaOozaru.Regular,
				  $"{tiquesDaFera} tiques de 0,1 s (a cena prende {cenaDaFera:0.##} s); cena {pl.CenaSegundos:0.##} s, prazo {pl.FormaSegundos:0.##} s; "
				  + $"fera {pl.Oozaru}");
			// (cada regua monta a cena dela: no jogo de antes o toque de cima ja tinha liberado o excedente)
			f.Ki = f.MaxKi * 1.3;
			x = XNaCena();
			Checa("(o pedido 264) ...e ACABADA A CENA DA FERA o X libera o Ki como sempre", Math.Abs(Razao() - 1) < 1e-9 && x.Descidas == 1,
				  $"{Razao():P0}, {x.Descidas} descida(s)");
			DesfazerOozaru(pl, "bancada: a fera se desfaz.");

			// ---- 9f. (2026-11-28, o pedido 264) a cena que nasce do PROPRIO X: o recuo pra uma forma que nao e a base
			// (o `RecuarPara` anuncia a forma de baixo pelo mesmo `AnunciarForma` da subida: com ela abaixo de 50% de maestria toca a cena
			// ENCURTADA dela, que prende o corpo -- e, sendo cena de transformacao, cala o toque dado no meio dela. "Sim, em toda cena".)
			DegrauDeCena RecuarDoSsj2(double maestriaDoSsj1)
			{
				Subir("ssj1", "ssj2");
				est.Maestria.Por(Catalogo.IdSsj1, maestriaDoSsj1);
				f.Ki = f.MaxKi;
				var anuncios = new List<(int Quem, string De, string Para, DegrauDeCena Degrau)>();
				EscutaDeAnuncios = anuncios;
				try { ReverterOuLiberar(pl); }
				finally { EscutaDeAnuncios = null; }
				f.Ki = f.MaxKi;
				return anuncios.LastOrDefault(a => a.Quem == pl.Id && a.Para == Catalogo.IdSsj1).Degrau;
			}
			DegrauDeCena degrauDoRecuo = RecuarDoSsj2(10);
			double cenaDoRecuo = pl.CenaSegundos;
			Checa("(montagem) do SSJ2 o X recua pro Super Saiyajin e, com ele em 10% de maestria, o servidor anuncia a cena ENCURTADA dele, que "
				  + "prende o corpo: a cena que nasce do proprio X",
				  Forma() == Catalogo.IdSsj1 && degrauDoRecuo == DegrauDeCena.Curta && cenaDoRecuo == presoNaCurta,
				  $"{Forma()}, {degrauDoRecuo}; cena {cenaDoRecuo:0.##} s (o roteiro curto prende {presoNaCurta:0.##} s), prazo {pl.FormaSegundos:0.##} s");
			Passar(2);
			double recuoAos2 = pl.CenaSegundos;
			x = XNaCena();
			Checa("(o pedido 264) **A CENA QUE NASCE DO PROPRIO X TAMBEM CALA O X**: do SSJ2, o segundo toque -- aos 2 s da cena curta do Super "
				  + "Saiyajin -- nao faz nada: a forma fica, o prazo da cena nao se mexe e nada sai do servidor alem do aviso",
				  Forma() == Catalogo.IdSsj1 && recuoAos2 > 0 && pl.CenaSegundos == recuoAos2 && x.Anuncios == 0 && x.Descidas == 0 && SoOAviso(x.Falas),
				  $"{Forma()}; cena {recuoAos2:0.##} -> {pl.CenaSegundos:0.##} s, {x.Anuncios} anuncio(s), {x.Descidas} descida(s) | {Ultimos(x.Falas)}");
			// (cada regua monta a cena dela)
			RecuarDoSsj2(10);
			int tiquesDoRecuo = Passar(3000);
			f.Ki = f.MaxKi;
			x = XNaCena();
			Checa("(o pedido 264) ...e SOLTA A CENA DO RECUO O SEGUNDO TOQUE RECUA: do Super Saiyajin pra base, passados os segundos que a cena "
				  + "curta prende",
				  Math.Abs(tiquesDoRecuo * 0.1 - presoNaCurta) < 0.15 && Forma() == Catalogo.IdBase && x.Anuncios == 1 && x.Descidas == 1,
				  $"{tiquesDoRecuo} tiques de 0,1 s (o roteiro curto prende {presoNaCurta:0.##} s); {Forma()}, {x.Anuncios} anuncio(s), {x.Descidas} descida(s)");
			degrauDoRecuo = RecuarDoSsj2(60);
			bool recuoSemCena = Forma() == Catalogo.IdSsj1 && !EmCena(pl) && pl.FormaSegundos == 0;
			x = XNaCena();
			Checa("(o pedido 264) (guarda) COM A FORMA DE BAIXO EM 50% DE MAESTRIA OU MAIS O RECUO NAO TEM CENA: dois toques seguidos "
				  + "vao do SSJ2 pra base",
				  recuoSemCena && Forma() == Catalogo.IdBase && x.Anuncios == 1,
				  $"recuo sem cena {recuoSemCena} ({degrauDoRecuo}); {Forma()}, {x.Anuncios} anuncio(s)");

			// =====================================================================
			GD.Print("[reverter] -- 10) no meio de uma cena de TRANSFORMACAO o C duplo e a tecla de forma nao fazem nada (267: \"Ignorar, como o X\") --");
			// =====================================================================
			// OS DOIS GESTOS PELA PORTA DO PACOTE DE CADA UM: o C duplo e a funcao que o despacho do `C2S.Transformar(true)` chama
			// (`SubirPeloCDuplo`), e a tecla de forma e o verbo `forma` pelo canal unico dos verbos (`Verbo`). O palco e o do bloco 9 -- a
			// cena nasce pelo funil de toda subida e o tempo passa pelo tique de verdade --, com o Super Saiyajin 2 AO ALCANCE do C: ja
			// desperto e visto, o poder acima da porta pessoal dele, e os grades fora do caminho do C (com eles ligados e o Super
			// Saiyajin em 50% de maestria ou mais, o C iria pro Grade 2).
			FormaDef ssj2 = Catalogo.Def("ssj2")!;
			double presoNoSsj2 = Cinematicas.NoDegrau(ssj2, DegrauDeCena.Curta)!.SegundosPreso;
			f.BP = Math.Max(f.BP, est.PortaDeBp(ssj2) * 1.05);
			est.GradesLigados = false;
			(List<string> Falas, int Anuncios) Gesto(Action gesto)
			{
				var anuncios = new List<(int Quem, string De, string Para, DegrauDeCena Degrau)>();
				EscutaDeAnuncios = anuncios;
				try
				{
					List<string> falas = Ouvir(gesto);
					return (falas, anuncios.Count(a => a.Quem == pl.Id));
				}
				finally { EscutaDeAnuncios = null; }
			}
			(List<string> Falas, int Anuncios) CDuplo() => Gesto(() => SubirPeloCDuplo(pl));
			(List<string> Falas, int Anuncios) Tecla(string id) => Gesto(() => Verbo(pl, "forma", id));
			// O SUPER SAIYAJIN 2 JA DO PERSONAGEM (desperto e visto), com esta maestria: abaixo de 50% a cena dele e a encurtada, e com
			// 50% ou mais ele entra sem cena. Com `desperto: false` ele ainda esta por despertar (e, sem raiva, o C nao tem pra onde subir).
			void OSsj2(double maestria, bool desperto = true)
			{
				if (desperto)
				{
					est.Liberar("ssj2");
					est.EstreiaVista.Add(Catalogo.Rede("ssj2"));
				}
				else
				{
					est.Liberadas.Remove(Catalogo.Rede("ssj2"));
					est.EstreiaVista.Remove(Catalogo.Rede("ssj2"));
				}
				est.Maestria.Por("ssj2", maestria);
			}
			// AOS 2 s DA CENA CURTA DO SUPER SAIYAJIN (10% de maestria nele), com o Super Saiyajin 2 como o `OSsj2` diz. Devolve o que
			// restavaDaCena da cena. CADA REGUA MONTA A CENA DELA: no jogo de antes o gesto da regua anterior ja tinha mudado a forma.
			double NaCurtaDoSsj1(double maestriaDoSsj2, bool ssj2Desperto = true)
			{
				EntrarNoSsj1(estreia: false);
				OSsj2(maestriaDoSsj2, ssj2Desperto);
				Passar(2);
				return pl.CenaSegundos;
			}
			// AOS 2 s DA CENA CURTA DO SUPER SAIYAJIN 2 (10% de maestria nele), tendo passado pelo Super Saiyajin com 60% (sem cena).
			double NaCurtaDoSsj2()
			{
				Subir(Catalogo.IdSsj1);
				est.Maestria.Por(Catalogo.IdSsj1, 60);
				OSsj2(10);
				f.Ki = f.MaxKi;
				EntrarNaForma(pl, ssj2);
				f.Ki = f.MaxKi;
				Passar(2);
				return pl.CenaSegundos;
			}

			// ---- 10a. o C duplo no meio da cena curta
			double restavaDaCena = NaCurtaDoSsj1(10);
			bool oCTemPraOndeSubir = est.Proxima(f.BP, Perfil(pl))?.Id == "ssj2";
			var doC = CDuplo();
			Checa("(montagem) aos 2 s da cena curta do Super Saiyajin o C TEM pra onde subir: o Super Saiyajin 2 esta ao alcance, e os dois "
				  + "prazos -- o da cena e o da transformacao -- andam juntos",
				  oCTemPraOndeSubir && restavaDaCena > 0 && restavaDaCena < presoNaCurta && pl.FormaSegundos == pl.CenaSegundos,
				  $"o proximo degrau do C: '{est.Proxima(f.BP, Perfil(pl))?.Id}'; restavam {restavaDaCena:0.##} s de cena (ela prende {presoNaCurta:0.##} s), "
				  + $"prazo {pl.FormaSegundos:0.##} s");
			Checa("(o pedido 267) **NO MEIO DA CENA DE TRANSFORMACAO O C DUPLO NAO FAZ NADA** (o dono: 'Ignorar, como o X'): aos 2 s da cena curta "
				  + "do Super Saiyajin a forma continua a mesma, o prazo da cena nao se mexe e nada sai do servidor alem do aviso (nenhuma forma anunciada)",
				  Forma() == Catalogo.IdSsj1 && restavaDaCena > 0 && pl.CenaSegundos == restavaDaCena && doC.Anuncios == 0 && SoOAviso(doC.Falas),
				  $"{Forma()}; cena {restavaDaCena:0.##} -> {pl.CenaSegundos:0.##} s, {doC.Anuncios} anuncio(s) | {Ultimos(doC.Falas)}");

			// O CONTRA-EXEMPLO: o jogo de antes nao tinha o portao. Com o prazo da transformacao zerado na mao, o MESMO pedido, na mesma cena...
			NaCurtaDoSsj1(10);
			pl.FormaSegundos = 0;
			doC = CDuplo();
			Checa("(o jogo de antes: sem o prazo da transformacao) o mesmo pedido, no meio da mesma cena, SOBE pro Super Saiyajin 2 e TROCA a "
				  + "tranca da cena pela dele -- o que a sonda do pedido 266 mediu: duas cenas no boneco, e o cabelo da que vira por ultimo",
				  Forma() == "ssj2" && doC.Anuncios == 1 && presoNoSsj2 > 0 && pl.CenaSegundos == presoNoSsj2,
				  $"{Forma()}, {doC.Anuncios} anuncio(s); a cena passou a prender {pl.CenaSegundos:0.##} s (a curta do Super Saiyajin 2 prende {presoNoSsj2:0.##} s)");

			// ---- 10b. passada a cena, o C duplo volta a valer
			EntrarNoSsj1(estreia: false);
			OSsj2(10);
			int tiquesDoC = Passar(3000);
			doC = CDuplo();
			Checa("(o pedido 267) ...e PASSADA A CENA O C DUPLO VOLTA A SER O DE SEMPRE: sobe pro Super Saiyajin 2, com o anuncio e a frase da forma",
				  Math.Abs(tiquesDoC * 0.1 - presoNaCurta) < 0.15 && Forma() == "ssj2" && doC.Anuncios == 1 && Disse(doC.Falas, "Super Saiyajin 2"),
				  $"{tiquesDoC} tiques de 0,1 s (a cena curta prende {presoNaCurta:0.##} s); {Forma()}, {doC.Anuncios} anuncio(s) | {Ultimos(doC.Falas)}");

			// ---- 10c. sem ter pra onde subir, em cena o C duplo tambem e ignorado: so da o aviso (no jogo de antes ele dizia o que faltava)
			NaCurtaDoSsj1(0, ssj2Desperto: false);
			bool semDegrau = est.Proxima(f.BP, Perfil(pl)) == null;
			doC = CDuplo();
			bool soOAvisoEmCena = SoOAviso(doC.Falas) && doC.Anuncios == 0;
			string ditoEmCena = Ultimos(doC.Falas);
			Passar(3000);
			doC = CDuplo();
			Checa("(o pedido 267) SEM TER PRA ONDE SUBIR, EM CENA O C DUPLO SO DA O AVISO: a frase que diz o que falta so sai depois de a cena "
				  + "soltar o corpo", semDegrau && soOAvisoEmCena && Forma() == Catalogo.IdSsj1 && doC.Anuncios == 0 && doC.Falas.Count > 0,
				  $"sem degrau {semDegrau}; em cena: [{ditoEmCena}]; depois dela: {Forma()} | {Ultimos(doC.Falas)}");

			// ---- 10d. a tecla de forma no meio da cena curta: a de outra forma, a da mesma e a da base
			restavaDaCena = NaCurtaDoSsj1(60);   // com 50% ou mais o Super Saiyajin 2 entraria SEM cena: no jogo de antes a tranca em curso zerava
			var daTecla = Tecla("ssj2");
			Checa("(o pedido 267) **NO MEIO DA CENA DE TRANSFORMACAO A TECLA DE FORMA NAO FAZ NADA**: aos 2 s da cena curta do Super Saiyajin, a "
				  + "tecla do Super Saiyajin 2 (que entraria sem cena) nao muda a forma, nao solta a tranca da cena e nada sai do servidor alem do aviso",
				  Forma() == Catalogo.IdSsj1 && restavaDaCena > 0 && pl.CenaSegundos == restavaDaCena && pl.FormaSegundos == restavaDaCena && daTecla.Anuncios == 0
				  && SoOAviso(daTecla.Falas),
				  $"{Forma()}; cena {restavaDaCena:0.##} -> {pl.CenaSegundos:0.##} s, prazo {pl.FormaSegundos:0.##} s, {daTecla.Anuncios} anuncio(s) "
				  + $"| {Ultimos(daTecla.Falas)}");
			restavaDaCena = NaCurtaDoSsj1(60);
			daTecla = Tecla(Catalogo.IdSsj1);
			Checa("(o pedido 267) ...NEM A TECLA DA MESMA FORMA: em cena o verbo so da o aviso -- a frase do 'ja esta' so sai depois",
				  Forma() == Catalogo.IdSsj1 && restavaDaCena > 0 && pl.CenaSegundos == restavaDaCena && daTecla.Anuncios == 0 && SoOAviso(daTecla.Falas),
				  $"{Forma()}; cena {restavaDaCena:0.##} -> {pl.CenaSegundos:0.##} s, {daTecla.Anuncios} anuncio(s) | {Ultimos(daTecla.Falas)}");
			restavaDaCena = NaCurtaDoSsj1(60);
			daTecla = Tecla(Catalogo.IdBase);
			Checa("(o pedido 267) ...NEM O PEDIDO DE VOLTAR A BASE pelo verbo (a descida que nao passa pela tecla X): a forma fica e a cena continua",
				  Forma() == Catalogo.IdSsj1 && restavaDaCena > 0 && pl.CenaSegundos == restavaDaCena && daTecla.Anuncios == 0 && SoOAviso(daTecla.Falas),
				  $"{Forma()}; cena {restavaDaCena:0.##} -> {pl.CenaSegundos:0.##} s, {daTecla.Anuncios} anuncio(s) | {Ultimos(daTecla.Falas)}");

			// O CONTRA-EXEMPLO, como o do C duplo: sem o prazo da transformacao, a MESMA tecla, na mesma cena...
			NaCurtaDoSsj1(60);
			pl.FormaSegundos = 0;
			daTecla = Tecla("ssj2");
			Checa("(o jogo de antes: sem o prazo da transformacao) a mesma tecla, no meio da mesma cena, ENTRA no Super Saiyajin 2 e ZERA a tranca "
				  + "da cena em curso -- o que a sonda do pedido 266 mediu: o corpo solto no servidor e o boneco preso na tela por mais 8,5 s",
				  Forma() == "ssj2" && daTecla.Anuncios == 1 && !EmCena(pl),
				  $"{Forma()}, {daTecla.Anuncios} anuncio(s), cena {pl.CenaSegundos:0.##} s");

			// ---- 10e. a tecla de uma forma de BAIXO, na cena curta do Super Saiyajin 2
			restavaDaCena = NaCurtaDoSsj2();
			daTecla = Tecla(Catalogo.IdSsj1);
			Checa("(o pedido 267) A TECLA DE UMA FORMA DE BAIXO TAMBEM: aos 2 s da cena curta do Super Saiyajin 2, a tecla do Super Saiyajin (que "
				  + "desceria a forma sem passar pela tecla X) nao faz nada",
				  Forma() == "ssj2" && restavaDaCena > 0 && restavaDaCena < presoNoSsj2 && pl.CenaSegundos == restavaDaCena && daTecla.Anuncios == 0
				  && SoOAviso(daTecla.Falas),
				  $"{Forma()}; cena {restavaDaCena:0.##} -> {pl.CenaSegundos:0.##} s (ela prende {presoNoSsj2:0.##} s), {daTecla.Anuncios} anuncio(s) "
				  + $"| {Ultimos(daTecla.Falas)}");

			// ---- 10f. passada a cena, a tecla de forma volta a valer
			EntrarNoSsj1(estreia: false);
			OSsj2(60);
			Passar(3000);
			daTecla = Tecla(Catalogo.IdSsj1);
			bool jaEsta = Disse(daTecla.Falas, "ja esta") && daTecla.Anuncios == 0;
			string ditoDaMesma = Ultimos(daTecla.Falas);
			daTecla = Tecla("ssj2");
			Checa("(o pedido 267) ...e PASSADA A CENA A TECLA DE FORMA VOLTA A SER A DE SEMPRE: a da mesma forma responde que ele 'ja esta' nela, e "
				  + "a do Super Saiyajin 2 entra nele", jaEsta && Forma() == "ssj2" && daTecla.Anuncios == 1,
				  $"a da mesma forma: [{ditoDaMesma}]; a do Super Saiyajin 2: {Forma()}, {daTecla.Anuncios} anuncio(s)");

			// ---- 10g. as guardas: ate onde a regra vai
			// a INSTANTANEA (50% de maestria ou mais) nao tem cena: nao ha o que calar
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			est.EstreiaVista.Add(Catalogo.Rede(Catalogo.IdSsj1));
			est.Maestria.Por(Catalogo.IdSsj1, 60);
			OSsj2(10);
			f.Ki = f.MaxKi;
			CDuplo();
			bool semCenaNoSsj1 = Forma() == Catalogo.IdSsj1 && !EmCena(pl) && pl.FormaSegundos == 0;
			doC = CDuplo();
			Checa("(o pedido 267) (guarda) A TRANSFORMACAO INSTANTANEA (50% de maestria ou mais) NAO TEM CENA: dois C duplos seguidos vao da base "
				  + "ao Super Saiyajin e dele ao Super Saiyajin 2", semCenaNoSsj1 && Forma() == "ssj2" && doC.Anuncios == 1,
				  $"no Super Saiyajin sem cena {semCenaNoSsj1}; depois {Forma()}, {doC.Anuncios} anuncio(s)");

			// a cena de OUTRO DONO (a fusao, o bio, a saga do Majin escrevem o prazo da cena direto) nao tem o prazo da transformacao
			EntrarNoSsj1(estreia: false);
			OSsj2(10);
			Passar(3000);
			pl.CenaSegundos = 5;
			doC = CDuplo();
			Checa("(o pedido 267) (guarda) ACABADA A TRANSFORMACAO, A CENA DE OUTRO DONO NAO CALA O C DUPLO: com o corpo preso por um prazo "
				  + "escrito por fora, o pedido sobe como sempre", Forma() == "ssj2" && doC.Anuncios == 1,
				  $"{Forma()}, {doC.Anuncios} anuncio(s), prazo da transformacao {pl.FormaSegundos:0.##} s");

			NaCurtaDoSsj1(10);
			pl.CenaSegundos = 0;   // a cena solta por fora no meio da transformacao (os palcos de bancada fazem isto a cada passo)
			double prazoAntesDoC = pl.FormaSegundos;
			doC = CDuplo();
			Checa("(o pedido 267) (guarda) SO A CENA QUE AINDA PRENDE CALA O C DUPLO: com o prazo da cena zerado por fora no meio da transformacao, "
				  + "o pedido sobe na hora", prazoAntesDoC > 0 && Forma() == "ssj2" && doC.Anuncios == 1,
				  $"{Forma()}, {doC.Anuncios} anuncio(s); a transformacao ainda contava {prazoAntesDoC:0.##} s antes do pedido");

			// o portao e do GESTO DE QUEM JOGA: a subida que o servidor decide por conta propria continua como era
			NaCurtaDoSsj1(10);
			Transformar(pl, subir: true);
			Checa("(o pedido 267) (guarda) O PORTAO E DO GESTO DE QUEM JOGA: a subida que o servidor decide por conta propria (o `Transformar` "
				  + "que a IA e o corpo de cena do trailer chamam) nao passa por ele -- no meio da cena, ela sobe como antes",
				  Forma() == "ssj2", Forma());

			// ---- 10h. a cena do Oozaru tambem e cena de transformacao (o pedido 264): cala os dois gestos
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			f.Ki = f.MaxKi;
			// (2026-12-06, o pedido 301) o degrau que o C subiria e medido ANTES da fera: dentro dela a escada nao oferece degrau nenhum (o
			// macaco gigante nao se transforma), e a contraprova desta regua e que havia pra onde subir
			string degrauDoCAntesDaFera = est.Proxima(f.BP, Perfil(pl))?.Id ?? "";
			VirarFera(pl, FormaOozaru.Regular);
			double cenaDaFera10 = pl.CenaSegundos;
			doC = CDuplo();
			string formaDepoisDoC = Forma();
			// (cada regua monta a cena dela: sem o portao do pedido 267 o C de cima mexe no corpo -- ate o pedido 301, subia por cima da fera)
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = pl.FormaSegundos = cenaDaFera10;
			// (2026-11-29, o pedido 268) A MESMA CENA, remontada na mao: a tecla de baixo e o SEGUNDO gesto ignorado dela -- o aviso ja saiu no C
			string formaAntesDaTecla = Forma();
			daTecla = Tecla(Catalogo.IdSsj1);
			Checa("(o pedido 267) NA CENA DO OOZARU O C DUPLO TAMBEM NAO FAZ NADA: com o corpo preso pela cena da fera, a escada continua na "
				  + "base e nada sai do servidor alem do aviso",
				  pl.Oozaru == FormaOozaru.Regular && cenaDaFera10 > 0 && degrauDoCAntesDaFera.Length > 0 && formaDepoisDoC == Catalogo.IdBase
				  && doC.Anuncios == 0 && SoOAviso(doC.Falas),
				  $"fera {pl.Oozaru}, a cena prende {cenaDaFera10:0.##} s; sem ela o C subiria pra '{degrauDoCAntesDaFera}'; depois do C: {formaDepoisDoC}, "
				  + $"{doC.Anuncios} anuncio(s) [{Ultimos(doC.Falas)}]");
			Checa("(o pedido 267) ...NEM A TECLA DE FORMA: na cena da fera a tecla do Super Saiyajin nao muda a forma e nada sai do servidor -- nem "
				  + "o aviso, que o C de cima ja deu nesta cena",
				  formaAntesDaTecla == Catalogo.IdBase && Forma() == Catalogo.IdBase && pl.CenaSegundos == cenaDaFera10 && daTecla.Anuncios == 0
				  && daTecla.Falas.Count == 0,
				  $"antes da tecla: {formaAntesDaTecla}; depois: {Forma()}, {daTecla.Anuncios} anuncio(s) [{Ultimos(daTecla.Falas)}]");
			// (2026-11-29, o pedido 268) A SEGUNDA CENA DA FERA: desfeita a fera e virada de novo -- com a escada na base o caminho nao passa
			// pelo anuncio da escada (`AnunciarForma`) --, quem devolve o aviso e o `MarcarCena` da propria cena da fera
			DesfazerOozaru(pl, "bancada: a fera se desfaz.");
			f.Ki = f.MaxKi;
			VirarFera(pl, FormaOozaru.Regular);
			double cenaDaOutraFera = pl.CenaSegundos;
			var naOutraFera = Tecla(Catalogo.IdSsj1);
			Checa("(o pedido 268) A CENA DA FERA TAMBEM DEVOLVE O AVISO: desfeita a fera e virada de novo, o primeiro gesto ignorado da segunda "
				  + "cena diz a frase -- e continua sem efeito",
				  pl.Oozaru == FormaOozaru.Regular && cenaDaOutraFera > 0 && pl.FormaSegundos == cenaDaOutraFera && SoOAviso(naOutraFera.Falas)
				  && naOutraFera.Anuncios == 0 && Forma() == Catalogo.IdBase,
				  $"fera {pl.Oozaru}, a cena prende {cenaDaOutraFera:0.##} s; {Forma()}, {naOutraFera.Anuncios} anuncio(s) "
				  + $"[{Ultimos(naOutraFera.Falas)}]");
			DesfazerOozaru(pl, "bancada: a fera se desfaz.");

			// =====================================================================
			GD.Print("[reverter] -- 11) o gesto ignorado no meio da cena AVISA, uma vez por cena (268: \"Mostrar a frase\") --");
			// =====================================================================
			// (as reguas de cima ja cobram a frase no primeiro toque ignorado de cada cena; aqui, o resto do combinado)
			NaCurtaDoSsj1(10);
			var primeiro = CDuplo();
			var segundo = Tecla("ssj2");
			var terceiro = XNaCena();
			Checa("(o pedido 268) **UM AVISO POR CENA**: na mesma cena curta, o C duplo ignorado diz 'a transformacao ainda nao terminou.' e a "
				  + "tecla de forma e o X ignorados em seguida ficam calados -- e os tres continuam sem efeito",
				  SoOAviso(primeiro.Falas) && segundo.Falas.Count == 0 && terceiro.Falas.Count == 0 && Forma() == Catalogo.IdSsj1
				  && primeiro.Anuncios + segundo.Anuncios + terceiro.Anuncios == 0,
				  $"C: [{Ultimos(primeiro.Falas)}]; tecla: [{Ultimos(segundo.Falas)}]; X: [{Ultimos(terceiro.Falas)}]; {Forma()}");
			// (a cena seguinte, marcada pelo funil de toda subida, devolve o aviso)
			NaCurtaDoSsj1(10);
			var naOutraCena = Tecla("ssj2");
			Checa("(o pedido 268) A CENA SEGUINTE AVISA DE NOVO: marcada outra cena de transformacao, o primeiro gesto ignorado dela diz a frase",
				  SoOAviso(naOutraCena.Falas) && Forma() == Catalogo.IdSsj1, $"[{Ultimos(naOutraCena.Falas)}]; {Forma()}");
			EntrarNoSsj1(estreia: false);
			OSsj2(10);
			Passar(3000);
			var depoisDaCena = CDuplo();
			Checa("(o pedido 268) PASSADA A CENA, NENHUM AVISO DESSES: o C duplo que vale sobe e diz so a frase da forma",
				  Forma() == "ssj2" && depoisDaCena.Anuncios == 1 && !Disse(depoisDaCena.Falas, NaoTerminou),
				  $"{Forma()}, {depoisDaCena.Anuncios} anuncio(s) | {Ultimos(depoisDaCena.Falas)}");
			// (a instantanea nao tem cena: nenhum aviso, e o gesto vale)
			est.Entrar(Catalogo.IdBase);
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			est.Maestria.Por(Catalogo.IdSsj1, 60);
			f.Ki = f.MaxKi;
			var naInstantanea = CDuplo();
			Checa("(o pedido 268) (guarda) SEM CENA NAO HA AVISO: a transformacao instantanea (50% de maestria ou mais) entra e nao diz a frase",
				  Forma() == Catalogo.IdSsj1 && !EmCena(pl) && !Disse(naInstantanea.Falas, NaoTerminou), $"{Forma()} | {Ultimos(naInstantanea.Falas)}");

			// ---- (2026-11-29, a revisao do pedido 268) a ESTREIA que nasce com o aviso da cena anterior JA DADO, e sem passar pela base: do
			// Super Saiyajin em cena pra estreia do Super Saiyajin 2, pelo funil de toda subida (o caminho da raiva que desperta a forma
			// seguinte no meio da cena). Quem devolve o aviso e a propria cena de estreia: nenhum anuncio da base vem antes dela.
			NaCurtaDoSsj1(0);
			var antesDaEstreia = CDuplo();
			est.EstreiaVista.Remove(Catalogo.Rede("ssj2"));
			f.Ki = f.MaxKi;
			var anunciosDoSsj2 = new List<(int Quem, string De, string Para, DegrauDeCena Degrau)>();
			EscutaDeAnuncios = anunciosDoSsj2;
			try { EntrarNaForma(pl, ssj2); }
			finally { EscutaDeAnuncios = null; }
			DegrauDeCena degrauDoSsj2 = anunciosDoSsj2.LastOrDefault(a => a.Quem == pl.Id && a.Para == "ssj2").Degrau;
			f.Ki = f.MaxKi;
			Passar(2);
			double estreiaDoSsj2Aos2 = pl.FormaSegundos;
			var naEstreiaDoSsj2 = XNaCena();
			Checa("(o pedido 268) A ESTREIA TAMBEM DEVOLVE O AVISO: com o aviso da cena curta do Super Saiyajin ja dado, a estreia do Super "
				  + "Saiyajin 2 nasce por cima dela (sem passar pela base), e o primeiro gesto ignorado da estreia diz a frase de novo",
				  SoOAviso(antesDaEstreia.Falas) && degrauDoSsj2 == DegrauDeCena.Estreia && Forma() == "ssj2" && estreiaDoSsj2Aos2 > 0
				  && SoOAviso(naEstreiaDoSsj2.Falas) && naEstreiaDoSsj2.Anuncios == 0 && naEstreiaDoSsj2.Descidas == 0,
				  $"na curta do SSJ1: [{Ultimos(antesDaEstreia.Falas)}]; o SSJ2 entrou no degrau {degrauDoSsj2}, {Forma()}, prazo "
				  + $"{estreiaDoSsj2Aos2:0.##} s; na estreia: [{Ultimos(naEstreiaDoSsj2.Falas)}], {naEstreiaDoSsj2.Anuncios} anuncio(s)");

			// ---- (2026-11-29, a revisao do pedido 268) quem PERDEU AS REDEAS ouve a recusa de sempre: no verbo a pergunta das redeas vem
			// ANTES da do aviso -- com a ordem trocada o possuido leria a frase da transformacao e gastaria o aviso da cena
			NaCurtaDoSsj1(60);
			(List<string> Falas, int Anuncios) semRedeas;
			AssumirOCorpo(pl, new Jandirus.Core.Ai.Cerebro { VidaCautelosa = 0, Inteligencia = 0 });
			try { semRedeas = Tecla("ssj2"); }
			finally { DevolverAsRedeas(pl); }
			var comRedeas = Tecla("ssj2");
			Checa("(o pedido 268) QUEM PERDEU AS REDEAS OUVE A RECUSA DE SEMPRE, e nao gasta o aviso da cena: no meio da cena curta, a tecla de "
				  + "forma do corpo possuido diz so 'voce nao manda neste corpo agora'; devolvidas as redeas, a tecla seguinte -- na mesma cena "
				  + "-- e a que diz a frase",
				  semRedeas.Falas.Count == 1 && Disse(semRedeas.Falas, "manda neste corpo") && SoOAviso(comRedeas.Falas) && !SemAsRedeas(pl)
				  && Forma() == Catalogo.IdSsj1 && semRedeas.Anuncios + comRedeas.Anuncios == 0,
				  $"sem as redeas: [{Ultimos(semRedeas.Falas)}]; com elas: [{Ultimos(comRedeas.Falas)}]; {Forma()}");

			// ---- (2026-11-29, a revisao do pedido 268) O INGLES DA FRASE, pelo tradutor do jogo com o dicionario do disco -- o que le quem
			// joga em ingles (texto sem linha no `lingua-en.json` sai em portugues)
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string emIngles = ingles.Traduzir(NaoTerminou);
			Checa("(o pedido 268) A FRASE TEM INGLES: o dicionario do jogo a traduz inteira -- quem joga em ingles nao a le em portugues",
				  emIngles != NaoTerminou && !ingles.ParecePortugues(emIngles), emIngles);
		}
		catch (Exception e)
		{
			Checa("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			CombatState.NocauteGuardaASobrecargaDeTeste = false;
			ReverterNaoLiberaDeTeste = false;
			ReverterVaiAoPisoDeTeste = false;
			EscutaDeAnuncios = null;
			EscutaDeGestos = null;
			if (pl.Oozaru != FormaOozaru.Nao) DesfazerOozaru(pl, "bancada: a fera se desfaz.");
			est.Maestria.Por(Catalogo.IdSsj1, maestriaDoSsj1DeAntes);
			est.Maestria.Por("ssj2", maestriaDoSsj2DeAntes);
			f.BP = bpDeAntes;
			if (f.KO) pl.Combate.Levantar();
			est.GradesLigados = gradesDeAntes;
			est.Liberadas.Clear();
			foreach (int r in liberadasDeAntes) est.Liberadas.Add(r);
			est.EstreiaVista.Clear();
			foreach (int r in estreiasDeAntes) est.EstreiaVista.Add(r);
			est.Atual = formaDeAntes;
			AplicarForma(pl);
			pl.CenaSegundos = 0;
			pl.FormaSegundos = 0;
			f.Ki = kiDeAntes;
			f.stamina = vigorDeAntes;
		}

		GD.Print($"[reverter] ================ {ok} OK, {falhou} FALHA(S) ================");
	}
}
