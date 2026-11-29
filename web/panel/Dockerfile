# The panel of LifeVerse: static pages served by nginx. Build from the root of the repository:
#   docker build -f web/panel/Dockerfile -t lifeverse-panel .
# Set API_URL to the public address of the API (https://...), and put the panel's address in the API's Panel__Origins.
FROM nginx:1.27-alpine
ENV API_URL=""
COPY web/panel/public/ /usr/share/nginx/html/
# the same letters, entrance picture and icon as the game, taken from the game itself
COPY unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/UI/Fonts/Fraunces-Medium.ttf unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/UI/Fonts/Fraunces-SemiBold.ttf unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/UI/Fonts/NunitoSans-Medium.ttf unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/UI/Fonts/NunitoSans-Bold.ttf unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/UI/Fonts/NunitoSans-ExtraBold.ttf /usr/share/nginx/html/fonts/
COPY unity/UnityClient/Assets/LifeVerse/UI/Resources/LifeVerse/Login/background.png /usr/share/nginx/html/img/background.png
COPY assets/brand/icon.ico /usr/share/nginx/html/favicon.ico
COPY web/panel/default.conf.template /etc/nginx/templates/default.conf.template
COPY web/panel/40-lifeverse-config.sh /docker-entrypoint.d/40-lifeverse-config.sh
RUN chmod +x /docker-entrypoint.d/40-lifeverse-config.sh && chmod -R a+rX /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=30s --timeout=3s CMD wget -q -O /dev/null http://127.0.0.1/health || exit 1
