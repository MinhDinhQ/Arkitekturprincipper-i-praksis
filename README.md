# Arkitekturprincipper-i-praksis
. Opsamling fra sidst - har I styr på x, y og z?

2. Factory-pattern til afkobling...

3. Arbejde med og snak om opgave 3 og 4 fra sidst; de er gengivet her:

Opgave 3. Vi skal have y-skaleret ConsoleSearch, så den opdeles i to komponenter: en konsol applikation som varetager interaktion med brugeren og et API som indeholder søgelogikken.

Opgave 4. Vi skal have lavet en web-app (brug gerne Blazor) til søgning, som anvender det API som blev lavet i opgave 3.


3. X-skalering af kode

Hvornår/hvorfor? Forudsætninger.
Hvordan: Loadbalancer
Skeduleringsstrategier
4. Arbejde med nedenstående opgave

Opgaver

Opgave 1
I søgemaskinen har vi nu fået isoleret selve søgelogikken i et tilstandsløst API. Dette skal nu x-skaleres. Gør dette ved at konstruere en LoadBalancer (som er et API), med en simpel eller måske mere generisk skeduleringsstrategi. Test ved at starte 2 eller flere instanser af søgelogikken og lad klienterne (console search og web search) bruge loadbalanceren. Sørg for at indføre mulighed for at se om det virker...



Status på jeres søgemaskiner - evt. præsentation/review

2. Bordet rundt om ideer til eksamensprojekter

3. y-skalering af data

Hvornår/hvorfor?
Søgemaskinen, hvis vi skalerer antal dokumenter...
4. Arbejde med nedenstående opgave

Opgaver

Opgave 6.1
Implementer y-skalering af databasen i søgemaskinen. Sørg for, at det sker ved at et givet dokument indekseres til netop en database. I skal ikke tilpasse indexeren så den kan dette, men derimod arbejde på søgningen. Overvej mindst 2 arkitekturløsninger på dette - og implementer en af dem...

I søgemaskinen kan man lave en y-skalering af databasen ved at et dokument kun indekseres i én database (dette svarer til at man splitter data på rækkeniveau). Så brug indekseren til at lave to databaser af forskellige dokumenter; fx. en database med mails fra de første 3 brugere, og en med mails fra de næste 3 brugere. Overvej - på arkitekturniveau flere løsninger herfra. Implementer den som I mener er den bedste (dette kan evt. gøres i eksamensprojektet). 