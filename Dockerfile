FROM node:20-alpine

WORKDIR /app/server

COPY server/package.json ./
RUN npm install --omit=dev

COPY server/ ./

ENV NODE_ENV=production
ENV PORT=8080

EXPOSE 8080

CMD ["npm", "start"]
